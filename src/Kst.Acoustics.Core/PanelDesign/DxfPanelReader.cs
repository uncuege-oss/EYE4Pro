using System.Globalization;

namespace Kst.Acoustics.Core.PanelDesign;

internal sealed class DxfPanelReader(CancellationToken token, IProgress<double>? progress)
{
    private readonly List<DxfEntity> model = [];
    private readonly Dictionary<string, (DxfEntity Header, List<DxfEntity> Items)> blocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DxfEntity> expanded = [];
    private readonly List<DxfShape> shapes = [];
    private readonly HashSet<string> errors = [];
    private int invalidNumbers;
    private int unitCode;
    private int visits;

    internal DxfAnalysisResult Read(string text)
    {
        token.ThrowIfCancellationRequested();
        progress?.Report(0);
        ReadSections(text);
        progress?.Report(0.25);
        var stack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < model.Count; i++)
        {
            Expand(model[i], DxfTransform.Identity, stack);
            if ((i & 127) == 0)
                progress?.Report(.25 + .40 * i / model.Count);
        }
        token.ThrowIfCancellationRequested();
        var result = DxfPanelTopology.Analyze(shapes, errors, token, progress);
        var unitDetected = TryUnitCodeToMeters(unitCode, out double scale);
        var diagnostics = errors.ToArray();
        var count = result.Openings.Count;
        var area = result.Openings.Sum(o => o.Area);
        var denominator = result.Openings.Sum(o => Math.Sqrt(Math.PI * o.Area));
        var raw = new DxfAnalysisResult(result.Area, area, result.Area > 0 ? area / result.Area : 0, count,
            count > 0 ? area / count : 0, denominator > 0 ? area / denominator : 0, expanded,
            UnitDetected: unitDetected, DetectedInsUnitsCode: unitCode, Openings: result.Openings,
            InvalidNumericValueCount: invalidNumbers)
        {
            PreviewContours = result.Contours,
            PanelBounds = result.Bounds,
            DiagnosticMessages = diagnostics,
            HasGeometryErrors = errors.Count > 0
        };
        progress?.Report(1);
        return raw.WithUnitScale(unitDetected ? scale : .001);
    }

    private void ReadSections(string text)
    {
        var records = new List<DxfEntity>();
        using var reader = new StringReader(text);
        DxfEntity? record = null;
        int count = 0, chars = 0;
        while (reader.ReadLine() is { } codeLine)
        {
            if ((count++ & 511) == 0)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(Math.Min(.20, .20 * chars / Math.Max(1, text.Length)));
            }
            chars += codeLine.Length + 1;
            string code = codeLine.Trim().TrimStart('\uFEFF');
            if (code.Length == 0) continue;
            if (reader.ReadLine() is not { } valueLine || !int.TryParse(code, out _))
            {
                errors.Add("DXF grup kodu ve değer satırları eşleştirilemedi. ASCII DXF biçiminde yeniden kaydedin.");
                break;
            }
            chars += valueLine.Length + 1;
            var value = valueLine.Trim();
            if (code == "0")
            {
                record = new DxfEntity { Type = value.ToUpperInvariant() };
                records.Add(record);
            }
            else record?.Pairs.Add(new(code, value));
        }

        var section = records.Any(r => r.Type == "SECTION") ? "" : "ENTITIES";
        List<DxfEntity>? definition = null;
        for (var i = 0; i < records.Count; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            var r = records[i];
            if (r.Type == "SECTION")
            {
                section = Text(r, "2").ToUpperInvariant();
                if (section == "HEADER")
                {
                    int index = r.Pairs.FindIndex(p => p.Code == "9" && p.Value.Equals("$INSUNITS", StringComparison.OrdinalIgnoreCase));
                    if (index >= 0 && index + 1 < r.Pairs.Count && r.Pairs[index + 1].Code == "70")
                        int.TryParse(r.Pairs[index + 1].Value, out unitCode);
                }
                continue;
            }
            if (r.Type == "ENDSEC") { section = ""; definition = null; continue; }
            if (section == "BLOCKS" && r.Type == "BLOCK")
            {
                definition = [];
                blocks[Text(r, "2")] = (r, definition);
                continue;
            }
            if (r.Type == "ENDBLK") { definition = null; continue; }
            var dest = section switch { "ENTITIES" => model, "BLOCKS" => definition, _ => null };
            if (dest == null || r.Type == "EOF") continue;
            if (r.Type == "POLYLINE")
            {
                while (i + 1 < records.Count && records[i + 1].Type == "VERTEX")
                {
                    var vertex = records[++i];
                    r.Pairs.Add(new("0", "VERTEX"));
                    r.Pairs.AddRange(vertex.Pairs);
                }
                if (i + 1 < records.Count && records[i + 1].Type == "SEQEND") i++;
            }
            // Model space only; printed layouts may contain a second copy of the panel.
            if (Text(r, "67") == "1" || (Text(r, "410") is { Length: > 0 } layout
                && !layout.Equals("Model", StringComparison.OrdinalIgnoreCase))) continue;
            dest.Add(r);
        }
    }

    private void Expand(DxfEntity entity, DxfTransform transform, HashSet<string> stack)
    {
        if ((visits++ & 127) == 0) token.ThrowIfCancellationRequested();
        if (entity.Type == "INSERT")
        {
            try { ExpandBlock(entity, transform, stack); }
            catch (FormatException exc)
            {
                if (exc is DxfNumberException) invalidNumbers++;
                errors.Add(exc.Message);
            }
            return;
        }
        if (entity.Type is "TEXT" or "MTEXT" or "DIMENSION" or "ATTRIB" or "ATTDEF" or "SEQEND" or "POINT"
            or "VIEWPORT" or "LEADER" or "MLEADER" or "MULTILEADER") return;
        if (entity.Type is not ("CIRCLE" or "ARC" or "ELLIPSE" or "SPLINE" or "LWPOLYLINE" or "POLYLINE" or "3DFACE" or "LINE"))
        {
            errors.Add($"{entity.Type} türü panel geometrisinde desteklenmiyor. İlgili şekli kapalı çoklu çizgiye dönüştürün veya çizimden çıkarın.");
            return;
        }
        try
        {
            var shape = DxfShapeReader.Read(entity, transform, token);
            expanded.Add(entity);
            shapes.Add(shape);
        }
        catch (FormatException ex)
        {
            if (ex is DxfNumberException) invalidNumbers++;
            errors.Add($"{entity.Type} {Text(entity, "5")}: {ex.Message}");
        }
    }

    private void ExpandBlock(DxfEntity r, DxfTransform parent, HashSet<string> stack)
    {
        var name = Text(r, "2");
        if (!blocks.TryGetValue(name, out var block)) throw new FormatException($"'{name}' blok tanımı bulunamadı.");
        if (stack.Count >= 64 || !stack.Add(name)) throw new FormatException($"'{name}' iç içe blok başvurusu çözülemedi.");
        try
        {
            var insert = Point(r);
            double sx = Number(r, "41", 1), sy = Number(r, "42", 1);
            var rotation = DxfTransform.Rotation(Number(r, "50") * Math.PI / 180);
            int columns = (int)Number(r, "70", 1), rows = (int)Number(r, "71", 1);
            if (columns < 1 || rows < 1 || sx == 0 || sy == 0) throw new FormatException("Blok dizisi veya ölçeği geçersiz.");
            double colSpacing = Number(r, "44"), rowSpacing = Number(r, "45");
            var placement = parent * DxfShapeReader.ObjectPlane(r) * DxfTransform.Translation(insert.X, insert.Y) * rotation;
            var basePoint = Point(block.Header);
            var baseTransform = DxfTransform.Scale(sx, sy) * DxfTransform.Translation(-basePoint.X, -basePoint.Y);
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < columns; col++)
                {
                    token.ThrowIfCancellationRequested();
                    var transform = placement * DxfTransform.Translation(col * colSpacing, row * rowSpacing) * baseTransform;
                    foreach (var child in block.Items) Expand(child, transform, stack);
                }
        }
        finally { stack.Remove(name); }
    }

    internal static string Text(DxfEntity entity, string key) => entity.Pairs.FirstOrDefault(p => p.Code == key)?.Value ?? "";
    internal static double Number(DxfEntity entity, string key, double fallback = 0)
        => entity.Pairs.FirstOrDefault(p => p.Code == key) is { } pair ? Number(pair) : fallback;

    internal static double Number(DxfPair pair)
        => double.TryParse(pair.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result)
            && double.IsFinite(result) ? result : throw new DxfNumberException($"{pair.Code} grup kodunda geçersiz sayısal değer var.");

    internal static DxfPoint Point(DxfEntity entity, string x = "10", string y = "20")
        => new(Number(entity, x), Number(entity, y));

    private static bool TryUnitCodeToMeters(int unit, out double scale)
    {
        scale = unit switch
        {
            1 => 0.0254,       // inches
            2 => 0.3048,       // feet
            3 => 1609.344,     // miles
            4 => 0.001,        // millimeters
            5 => 0.01,         // centimeters
            6 => 1.0,          // metres
            7 => 1000.0,       // kilometers
            8 => 2.54e-8,      // microinches
            9 => 0.0000254,    // mils
            10 => 0.9144,      // yards
            11 => 1e-10,       // angstroms
            12 => 1e-9,        // nanometers
            13 => 1e-6,        // microns
            14 => 0.1,         // decimetres
            15 => 10.0,        // decameters
            16 => 100.0,       // hectometers
            17 => 1e9,         // gigameters
            18 => 149_597_870_700.0,       // astronomical units
            19 => 9_460_730_472_580_800.0, // light years
            20 => 30_856_775_814_913_672.0, // parsecs
            _ => double.NaN
        };
        return double.IsFinite(scale);
    }
}
