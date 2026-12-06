using System.Globalization;
using System.Text;
using Kst.Acoustics.Core.NoiseBarrier;
using SkiaSharp;

namespace Kst.Acoustics.App.Reports;

public static class NoiseBarrierPdfReport
{
    private static readonly int[] Frequencies = [63, 125, 250, 500, 1000, 2000, 4000, 8000];
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static byte[] Create(NoiseBarrierProject project)
    {
        using var stream = new MemoryStream();
        using var document = SKDocument.CreatePdf(stream)
            ?? throw new InvalidOperationException("PDF oluşturucusu başlatılamadı.");
        using var layout = new PageLayout(document);
        var building = project.Building;
        var active = project.Receivers.Where(receiver => receiver.HasResult).ToArray();
        layout.Section("Proje ve hesap koşulları");
        layout.Line(project.Name);
        layout.Line($"Tarih: {DateTime.Now.ToString("dd.MM.yyyy HH:mm", Turkish)}");
        layout.Line($"Yöntem: {MethodName(project.Method)}");
        layout.Line($"Bina: {Number(building.Width)} × {Number(building.Depth)} × {Number(building.Height)} m. Merkez X: {Number(building.CenterX)} m. Cephe Y: {Number(building.CenterY)} m. Taban kotu: {Number(building.BaseZ)} m.");
        layout.Line($"Alıcı ızgarası: {building.FacadeGridColumns} × {building.FacadeGridRows}. Cephe uzaklığı: {Number(building.FacadeReceiverOffset)} m. Kat yüksekliği: {Number(building.FloorHeight)} m.");
        layout.Line($"Hava sıcaklığı: {Number(project.AirTemperature)} °C. Bağıl nem: %{Number(project.RelativeHumidity)}. Zemin katsayısı: {Number(project.GroundAbsorption)}.");
        layout.Line($"Cephe yansımaları: {(project.EnableFacadeReflections ? "etkin" : "kapalı")}. Cephe katsayısı: {Number(project.FacadeReflectionCoefficient)}. Bariyer katsayısı: {Number(project.BarrierReflectionCoefficient)}. Yansıma derecesi: {project.MaxReflectionOrder}.");

        layout.Section("Alıcı özeti");
        layout.Line($"{active.Length} alıcıda geçerli hesap sonucu, {project.Receivers.Count} kayıtlı alıcı.");
        if (active.Length > 0)
        {
            var before = EnergyAverage(active.Select(receiver => receiver.TotalDbANoBarrier));
            var after = EnergyAverage(active.Select(receiver => receiver.TotalDbAWithBarrier));
            var loudest = active.MaxBy(receiver => receiver.TotalDbAWithBarrier)!;
            var smallestBenefit = active.MinBy(receiver => receiver.InsertionLoss)!;
            layout.Line($"Enerji ortalamaları: bariyersiz {Number(before)} dB(A), bariyerli {Number(after)} dB(A), fark {Number(before - after)} dB.");
            layout.Line($"En yüksek bariyerli seviye: R{loudest.Id}, {Number(loudest.TotalDbAWithBarrier)} dB(A). En düşük iyileştirme: R{smallestBenefit.Id}, {Number(smallestBenefit.InsertionLoss)} dB.");
        }

        layout.Section("Bariyer geometrisi ve atanan malzemeler");
        if (project.Barriers.Count == 0)
            layout.Line("Bariyer kaydı bulunmuyor.");
        foreach (var barrier in project.Barriers)
        {
            var material = project.EmbeddedMaterials.FirstOrDefault(row =>
                string.Equals(row.Id, barrier.MaterialId, StringComparison.OrdinalIgnoreCase));
            var materialName = material?.Name ?? (string.IsNullOrWhiteSpace(barrier.MaterialId)
                ? "atanmamış" : $"{barrier.MaterialId} (bulunamadı)");
            layout.Line($"{barrier.Name} | {(barrier.IsEnabled ? "etkin" : "kapalı")} | Malzeme: {materialName}");
            layout.Line($"  Uzunluk {Number(barrier.Length)} m, yükseklik {Number(barrier.Height)} m, cepheye uzaklık {Number(barrier.DistanceFromBuilding)} m, merkez X {Number(barrier.CenterX)} m, alt kot {Number(barrier.BaseZ)} m.");
            layout.Line($"  Soğurucu yüz: kaynak tarafı {(barrier.HasAbsorptiveSourceSide ? "açık" : "kapalı")}, alıcı tarafı {(barrier.HasAbsorptiveReceiverSide ? "açık" : "kapalı")}.");
        }

        foreach (var material in project.EmbeddedMaterials.DistinctBy(row => row.Id, StringComparer.OrdinalIgnoreCase))
        {
            layout.Line($"{material.Name} ({material.Id}) — Rw {Number(material.Rw)} dB, NRC {Number(material.Nrc)}, kalınlık {Number(material.ThicknessMm)} mm, yüzey kütlesi {Number(material.SurfaceMass)} kg/m².");
            layout.Line($"  TL (dB): {BandValues(material.TransmissionLoss)}");
            layout.Line($"  Soğurma α: {BandValues(material.AbsorptionCoefficients)}");
        }

        layout.Section("Kaynak geometrisi ve emisyon girdileri");
        if (project.Sources.Count == 0)
            layout.Line("Kaynak kaydı bulunmuyor.");
        foreach (var source in project.Sources)
        {
            var type = source.Type switch { SourceType.Traffic => "Trafik", SourceType.Line => "Çizgisel", _ => "Noktasal" };
            layout.Line($"{source.Name} | {type} | {(source.IsEnabled ? "etkin" : "kapalı")} | X {Number(source.X)} m, Y {Number(source.Y)} m, Z {Number(source.Z)} m.");
            if (source.IsLineLike)
                layout.Line($"  Çizgi sonu: X {Number(source.XEnd)} m, Y {Number(source.YEnd)} m.");
            if (source.IsTraffic)
            {
                layout.Line($"  Trafik profili: {TrafficName(source.TrafficModel)}. Debi {Number(source.TrafficFlowVehiclesPerHour)} taşıt/sa, hız {Number(source.AverageSpeedKmh)} km/sa, ağır taşıt %{Number(source.HeavyVehiclePercent)}.");
            }
            else
            {
                layout.Line($"  Toplam ses gücü Lw: {Number(source.OverallLw)} dB.");
                layout.Line($"  Bant girdileri: {BandValues(source.Lw)}");
            }

            var emission = NoiseBarrierEngine.GetSourceEmissionBands(source);
            if (emission.Count > 0)
            {
                var powerUnit = source.IsTraffic ? "dB/m" : "dB";
                layout.Line($"  Hesapta kullanılan oktav Lw ({powerUnit}): {BandValues(emission)}");
            }
        }

        layout.Section("Alıcı listesi ve oktav bantları");
        layout.Line("Bant satırları: bariyersiz / bariyerli seviye (dB). Özet seviyeler dB(A).");
        foreach (var receiver in project.Receivers)
        {
            layout.Reserve(receiver.HasResult ? 50 : 18);
            var label = $"R{receiver.Id} · Kat {receiver.FloorNumber} · X {Number(receiver.X)} m, Y {Number(receiver.Y)} m, Z {Number(receiver.Z)} m";
            if (!receiver.HasResult)
            {
                layout.Line($"{label} | {(receiver.IsEnabled ? "hesaplanmadı" : "kapalı")}");
                continue;
            }

            layout.Line($"{label} | {Number(receiver.TotalDbANoBarrier)} / {Number(receiver.TotalDbAWithBarrier)} dB(A) | IL {Number(receiver.InsertionLoss)} dB");
            foreach (var group in Frequencies.Chunk(4))
                layout.Line("  " + string.Join("  |  ", group.Select(frequency =>
                    $"{frequency} Hz: {Band(receiver.LevelNoBarrier, frequency)} / {Band(receiver.LevelWithBarrier, frequency)}")));
        }

        if (project.ValidationWarnings.Count > 0)
        {
            layout.Section("Hesap uyarıları");
            foreach (var warning in project.ValidationWarnings)
                layout.Line($"• {warning}");
        }

        layout.Section("Model kapsamı");
        layout.Line("Sonuçlar mühendislik tahminidir. Malzeme bantları, kaynak emisyonu ve çevresel varsayımlar sonucu etkiler. Trafik profillerinin önizleme ve saha ölçümüyle doğrulama kapsamını hesap uyarılarıyla birlikte değerlendirin.");
        layout.Finish();
        document.Close();
        return stream.ToArray();
    }

    public static string CreateReceiverCsv(NoiseBarrierProject project)
    {
        var csv = new StringBuilder("Alıcı;Kat;X_m;Y_m;Z_m;Durum;Frekans_Hz;Bariyersiz_bant_dB;Bariyerli_bant_dB;Bant_IL_dB;Bariyersiz_dBA;Bariyerli_dBA;IL_dB\r\n");
        foreach (var receiver in project.Receivers)
        {
            var state = receiver.HasResult ? "Geçerli" : receiver.IsEnabled ? "Hesaplanmadı" : "Kapalı";
            foreach (var frequency in Frequencies)
            {
                var before = LevelOrNull(receiver, receiver.LevelNoBarrier, frequency);
                var after = LevelOrNull(receiver, receiver.LevelWithBarrier, frequency);
                csv.AppendJoin(';',
                    receiver.Id, receiver.FloorNumber, Invariant(receiver.X), Invariant(receiver.Y), Invariant(receiver.Z),
                    state, frequency, Invariant(before), Invariant(after), Invariant(before - after),
                    Invariant(receiver.NoBarrierDisplay), Invariant(receiver.WithBarrierDisplay), Invariant(receiver.InsertionLossDisplay));
                csv.Append("\r\n");
            }
        }
        return csv.ToString();
    }

    private static double? LevelOrNull(ReceiverPoint receiver, Dictionary<double, double> values, int frequency) =>
        receiver.HasResult && values.TryGetValue(frequency, out var value) && double.IsFinite(value) ? value : null;
    private static string Invariant(double? value) =>
        value is { } number && double.IsFinite(number) ? number.ToString("G", CultureInfo.InvariantCulture) : "";
    private static string Number(double value) =>
        double.IsFinite(value) ? value.ToString("0.##", Turkish) : "—";
    private static string Band(IReadOnlyDictionary<double, double> values, int frequency) =>
        values.TryGetValue(frequency, out var value) ? Number(value) : "—";
    private static string BandValues(IReadOnlyDictionary<double, double> values) =>
        string.Join("  |  ", Frequencies.Select(frequency => $"{frequency} Hz: {Band(values, frequency)}"));

    private static double EnergyAverage(IEnumerable<double> values)
    {
        var levels = values.Where(double.IsFinite).ToArray();
        if (levels.Length == 0)
            return double.NaN;
        var maximum = levels.Max();
        return maximum + 10 * Math.Log10(levels.Average(value => Math.Pow(10, (value - maximum) / 10)));
    }

    private static string MethodName(DiffractionMethod method) => method switch
    {
        DiffractionMethod.Maekawa => "Maekawa",
        DiffractionMethod.Iso9613_2 => "ISO 9613-2 yaklaşımı",
        _ => "Kurze–Anderson"
    };

    private static string TrafficName(TrafficEmissionModel model) => model switch
    {
        TrafficEmissionModel.CnossosEuPreview => "CNOSSOS-EU benzeri",
        TrafficEmissionModel.FhwaTnmPreview => "FHWA TNM benzeri",
        TrafficEmissionModel.NmpbRoutesPreview => "NMPB benzeri",
        _ => "Mühendislik önizlemesi"
    };

    private sealed class PageLayout(SKDocument document) : IDisposable
    {
        private const float Width = 595;
        private const float Height = 842;
        private const float Margin = 42;
        private const float TextWidth = Width - 2 * Margin;
        private const float EndY = 793;
        private readonly SKTypeface _typeface = SKTypeface.FromFamilyName("Arial");
        private readonly SKPaint _body = new() { Color = new SKColor(26, 47, 61), IsAntialias = true };
        private readonly SKPaint _accent = new() { Color = new SKColor(12, 84, 121), IsAntialias = true };
        private SKCanvas? _canvas;
        private float _y;
        private int _page;

        public void Reserve(float height)
        {
            if (_canvas is null || _y + height > EndY)
                OpenPage();
        }

        private void OpenPage()
        {
            Finish();
            _canvas = document.BeginPage(Width, Height);
            _page++;
            using var header = new SKFont(_typeface, 14) { Embolden = true };
            _canvas.DrawText("EYE4PRO Acoustics · Ses bariyeri raporu", Margin, 35, SKTextAlign.Left, header, _accent);
            _canvas.DrawLine(Margin, 47, Width - Margin, 47, _accent);
            _y = 67;
        }

        public void Section(string text)
        {
            Reserve(40);
            _y += 6;
            Draw(text, 12, 19, true);
        }

        public void Line(string text) => Draw(text, 9, 13, false);

        private void Draw(string text, float size, float leading, bool heading)
        {
            using var font = new SKFont(_typeface, size) { Embolden = heading };
            foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
            {
                var remaining = paragraph.AsSpan();
                while (!remaining.IsEmpty)
                {
                    var fit = FittingLength(remaining, font);
                    if (fit < remaining.Length)
                    {
                        if (char.IsHighSurrogate(remaining[fit - 1]) && char.IsLowSurrogate(remaining[fit]))
                            fit--;
                        var space = remaining[..fit].LastIndexOf(' ');
                        if (space > 0)
                            fit = space;
                    }
                    Reserve(leading);
                    _canvas!.DrawText(remaining[..fit].ToString(), Margin, _y, SKTextAlign.Left,
                        font, heading ? _accent : _body);
                    _y += leading;
                    remaining = remaining[fit..].TrimStart();
                }
            }
        }

        private static int FittingLength(ReadOnlySpan<char> text, SKFont font)
        {
            var upper = Math.Min(text.Length, 512);
            if (font.MeasureText(text[..upper]) <= TextWidth)
                return upper;

            var lower = 1;
            while (lower < upper)
            {
                var middle = (lower + upper + 1) / 2;
                if (font.MeasureText(text[..middle]) <= TextWidth)
                    lower = middle;
                else
                    upper = middle - 1;
            }
            return lower;
        }

        public void Finish()
        {
            if (_canvas is null)
                return;
            using var footer = new SKFont(_typeface, 9);
            _canvas.DrawLine(Margin, 805, Width - Margin, 805, _accent);
            _canvas.DrawText($"Sayfa {_page}", Width - Margin, 821, SKTextAlign.Right, footer, _body);
            document.EndPage();
            _canvas = null;
        }

        public void Dispose()
        {
            Finish();
            _typeface.Dispose();
            _body.Dispose();
            _accent.Dispose();
        }
    }
}
