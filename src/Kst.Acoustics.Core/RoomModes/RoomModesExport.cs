using System.Globalization;
using System.Text;
using Kst.Acoustics.Core.Common;
using Kst.Acoustics.Core.RoomModes.Diffusers;
using netDxf;
using netDxf.Entities;
using netDxf.Tables;
using netDxf.Units;

namespace Kst.Acoustics.Core.RoomModes;

public static class RoomModesExport
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static string Number(double value) => value.ToString("R", Turkish);

    public static void WriteModesCsv(string path, IReadOnlyList<RoomMode> modes, CancellationToken token = default)
    {
        WriteCsv(path, writer =>
        {
            writer.WriteLine("Frekans [Hz];nx;ny;nz;Mod tipi");
            foreach (var mode in modes)
            {
                token.ThrowIfCancellationRequested();
                string type = mode.Type switch { RoomModeType.Axial => "Eksenel", RoomModeType.Tangential => "Teğetsel", _ => "Eğik" };
                writer.WriteLine($"{Number(mode.Frequency)};{mode.Nx};{mode.Ny};{mode.Nz};{type}");
            }
        });
    }

    public static void WritePanelCsv(string path, DiffuserPanelResult panel)
    {
        RequireGeometry(panel);
        WriteCsv(path, writer =>
        {
            string decision = $";{panel.SuitabilityText};{panel.ClippedElementCount};{Number(panel.RequiredMaxDepthMm)}";
            const string decisionHeader = ";Uygunluk;Kırpılan eleman sayısı;Gerekli en büyük derinlik [mm]";
            if (panel is DiffuserDesignResult qrd)
            {
                writer.WriteLine("Kuyu;Kalıntı;Net genişlik [mm];Derinlik [mm];Panel yüksekliği [mm];Bölücü [mm];Nominal hedef [Hz]" + decisionHeader);
                foreach (var well in qrd.Wells)
                    writer.WriteLine($"{well.Index};{well.Residue};{Number(well.WidthMm)};{Number(well.DepthMm)};{Number(qrd.PanelHeightMm)};{Number(qrd.DividerThicknessMm)};{Number(qrd.TargetFrequencyHz)}{decision}");
            }
            else if (panel is SkylineDiffuserResult skyline)
            {
                writer.WriteLine("Satır;Sütun;Kalıntı;Kenar [mm];Blok yüksekliği [mm];Nominal hedef [Hz]" + decisionHeader);
                foreach (var cell in skyline.Cells)
                    writer.WriteLine($"{cell.Row};{cell.Column};{cell.Residue};{Number(cell.SizeMm)};{Number(cell.DepthMm)};{Number(skyline.TargetFrequencyHz)}{decision}");
            }
        });
    }

    private static void WriteCsv(string path, Action<TextWriter> write)
    {
        CheckExtension(path, ".csv");
        GuvenliDosyaYazmaServisi.AkisYaz(path, stream =>
        {
            using var writer = new StreamWriter(stream, new UTF8Encoding(true), 65536, leaveOpen: true);
            write(writer);
        });
    }

    public static void WritePanelDxf(string path, DiffuserPanelResult panel)
    {
        CheckExtension(path, ".dxf");
        RequireGeometry(panel);
        var doc = new DxfDocument();
        doc.DrawingVariables.InsUnits = DrawingUnits.Millimeters;
        string geometryNote;
        if (panel is DiffuserDesignResult qrd)
        {
            DrawWells(doc, qrd);
            geometryNote = $"QRD | bölücü {Number(qrd.DividerThicknessMm)} mm | iki dış kenarda yarım bölücü | kuyu tabanı Z=-derinlik";
        }
        else
        {
            DrawSkyline(doc, (SkylineDiffuserResult)panel);
            geometryNote = "Skyline | bitişik kare bloklar | taban Z=0, üst yüz Z=blok yüksekliği";
        }

        var labels = new Layer("M06_NOTLAR");
        double labelHeight = Math.Clamp(panel.PanelWidthMm / 70, 3, 25);
        var notes = new[] { "EYE4PRO M06 | 1 çizim birimi = 1 mm | akustik yüzey geometrisi",
            geometryNote, $"Hedef {Number(panel.TargetFrequencyHz)} Hz | {panel.SuitabilityText} | kırpılan eleman {panel.ClippedElementCount}" };
        for (int i = 0; i < notes.Length; i++)
            doc.Entities.Add(new Text(notes[i], new Vector3(0, -(i + 1) * 1.8 * labelHeight, 0), labelHeight) { Layer = labels });

        GuvenliDosyaYazmaServisi.AkisYaz(path, stream =>
        {
            if (!doc.Save(stream)) throw new IOException("Difüzör DXF dosyası yazılamadı.");
        });
    }

    private static void RequireGeometry(DiffuserPanelResult panel)
    {
        if (panel is not (DiffuserDesignResult or SkylineDiffuserResult) || !panel.HasGeometry)
            throw new InvalidDataException("Geçerli panel geometrisi gerekli.");
    }

    private static void CheckExtension(string path, string extension)
    {
        if (!string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Çıktı uzantısı {extension} olmalıdır.");
    }

    private static void DrawWells(DxfDocument doc, DiffuserDesignResult panel)
    {
        var face = new Layer("QRD_KUYU");
        var divider = new Layer("QRD_BOLUCU");
        double t = panel.DividerThicknessMm, h = panel.PanelHeightMm, cursor = 0;
        for (int i = 0; i < panel.Wells.Count; i++)
        {
            var well = panel.Wells[i];
            double left = cursor + (i == 0 ? t / 2 : t), right = left + well.WidthMm;
            if (left > cursor) Rectangle(doc, divider, cursor, 0, left, h, 0);
            Rectangle(doc, face, left, 0, right, h, -well.DepthMm);
            if (t > 0 || i == 0)
                Wall(doc, divider, left, 0, left, h, -well.DepthMm, 0);
            double nextDepth = t == 0 && i + 1 < panel.Wells.Count ? panel.Wells[i + 1].DepthMm : 0;
            Wall(doc, divider, right, 0, right, h, -Math.Max(well.DepthMm, nextDepth), 0);
            cursor = right;
        }
        if (t > 0) Rectangle(doc, divider, cursor, 0, panel.PanelWidthMm, h, 0);
    }

    private static void DrawSkyline(DxfDocument doc, SkylineDiffuserResult panel)
    {
        var face = new Layer("SKYLINE_YUZEY");
        var side = new Layer("SKYLINE_YAN");
        var heights = panel.Cells.ToDictionary(c => (c.Row, c.Column), c => c.DepthMm);
        foreach (var cell in panel.Cells)
        {
            double w = cell.SizeMm, x = (cell.Column - 1) * w, y = (cell.Row - 1) * w, z = cell.DepthMm;
            Rectangle(doc, face, x, y, x + w, y + w, z);
            Wall(doc, side, x, y, x, y + w, heights.GetValueOrDefault((cell.Row, cell.Column - 1)), z);
            Wall(doc, side, x + w, y, x + w, y + w, heights.GetValueOrDefault((cell.Row, cell.Column + 1)), z);
            Wall(doc, side, x, y, x + w, y, heights.GetValueOrDefault((cell.Row - 1, cell.Column)), z);
            Wall(doc, side, x, y + w, x + w, y + w, heights.GetValueOrDefault((cell.Row + 1, cell.Column)), z);
        }
    }

    private static void Rectangle(DxfDocument doc, Layer layer, double x0, double y0, double x1, double y1, double z) =>
        doc.Entities.Add(new Face3D(new Vector3(x0, y0, z), new Vector3(x1, y0, z),
            new Vector3(x1, y1, z), new Vector3(x0, y1, z)) { Layer = layer });

    private static void Wall(DxfDocument doc, Layer layer, double x0, double y0, double x1, double y1, double low, double high)
    {
        if (high <= low) return;
        doc.Entities.Add(new Face3D(new Vector3(x0, y0, low), new Vector3(x1, y1, low),
            new Vector3(x1, y1, high), new Vector3(x0, y0, high)) { Layer = layer });
    }
}
