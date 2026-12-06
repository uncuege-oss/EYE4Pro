using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.PanelDesign;
using Kst.Acoustics.Core.Projects;

namespace Kst.Acoustics.App.ViewModels;

public partial class PanelDesignViewModel
{
    [ObservableProperty] private bool _useMeasuredScattering;
    [ObservableProperty] private string _scatteringBandsText = "";
    [ObservableProperty] private string _scatteringSource = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanUpdateLibraryEntry))] private string _libraryMaterialId = "";
    [ObservableProperty] private bool _updateExistingLibraryEntry;
    public bool CanUpdateLibraryEntry => !string.IsNullOrWhiteSpace(LibraryMaterialId);

    private static readonly int[] OutputFrequencies = [63, 125, 250, 500, 1000, 2000, 4000, 8000];
    private const string EmptyFrequencyMessage = "Hesapta katman yok; frekans tablosu üretilmedi.";
    private readonly MaterialDatabase? _outputLibrary;
    public PanelDesignViewModel(MaterialDatabase library) : this() => _outputLibrary = library;
    private Window? OutputOwner => DialogOwner
        ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    private sealed record OutputLayer(string Name, double Thickness, bool Included, string Description);
    private sealed record OutputSnapshot(string Name, DateTime Date, OutputLayer[] Layers,
        KeyValuePair<int, double>[] Bands, string Nrc, string Alpha, string Class, string Resonance,
        string AbsorptionSource, string Assumptions, string GeometrySource, string DxfSummary, string[] DxfDetails, string[] Warnings,
        double[] Scattering, string ScatteringKind, string ScatteringReference);
    private OutputSnapshot CaptureOutput(PanelDesignCalculation result)
    {
        var layers = Layers.Select(l => new OutputLayer(l.Name, l.Thickness, l.IsIncludedInCalculation, DescribeLayer(l))).ToArray();
        var included = layers.Where(l => l.Included).ToArray();
        string name = string.IsNullOrWhiteSpace(DesignName)
            ? (included.Length > 0 ? included[0].Name + " Tasarımı" : "Panel tasarımı") : DesignName.Trim();
        var scattering = GetOutputScattering(Layers.Any(l => l.IsIncludedInCalculation && l.IsPerforated));
        var bands = included.Length == 0 ? [] : result.DiffuseOctaveBands.OrderBy(kv => kv.Key).ToArray();
        string alpha = result.AlphaW.Value.ToString("0.00");
        if (!string.IsNullOrEmpty(result.AlphaW.ShapeIndicators)) alpha += $"({result.AlphaW.ShapeIndicators})";
        string estimatedResonance = result.ResonanceHz is double frequency && frequency > 0
            ? $"{frequency:F1} Hz (panel ve arka boşluk için yaklaşık)" : "Bu katman dizilimi için uygulanamaz.";
        return new OutputSnapshot(name, DateTime.Now, layers, bands,
            included.Length == 0 ? "—" : result.Nrc.ToString("F2"), included.Length == 0 ? "—" : alpha,
            included.Length == 0 ? "—" : TmmCalculator.CalculateAbsorptionClass(result.AlphaW.Value), estimatedResonance,
            $"Yutuculuk kaynağı: Katman parametrelerinden aktarım matrisi (TMM) hesabı. Rastgele geliş modeli: {DiffuseModelName}.",
            CalculationAssumptionSummary,
            Layers.Any(l => l.IsIncludedInCalculation && l.UsesCustomOpenings)
                ? "Geometri güven kaynağı: İçe aktarılan DXF konturlarının geometrik denetimi."
                : "Geometri kaynağı: Parametrik katman ölçüleri.",
            DxfQualitySummary, Lines(DxfQualityDetails),
            Lines(WarningMessage).Select(w => w.Replace("⚠️ ", "")).ToArray(), scattering.Bands, scattering.Kind, scattering.Reference);
    }

    private (double[] Bands, string Kind, string Reference) GetOutputScattering(bool hasPerforated)
    {
        if (!UseMeasuredScattering)
        {
            double[] bands = hasPerforated ? [0.10, 0.10, 0.10, 0.10, 0.20, 0.30, 0.40, 0.35] : Enumerable.Repeat(0.10, 8).ToArray();
            return (bands, "Varsayım", "EYE4PRO M02 varsayılan saçılma katsayıları (katman türüne göre).");
        }
        var fields = ScatteringBandsText.Split([';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 8) throw new InvalidDataException("Saçılma için 63 Hz–8 kHz sırasıyla sekiz katsayı girin.");
        var values = new double[8];
        for (int band = 0; band < 8; band++)
        {
            if (!double.TryParse(fields[band].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out values[band])
                || !double.IsFinite(values[band]) || values[band] is < 0 or > 1)
                throw new InvalidDataException($"{OutputFrequencies[band]} Hz saçılma katsayısı 0–1 aralığında olmalı.");
        }
        if (string.IsNullOrWhiteSpace(ScatteringSource)) throw new InvalidDataException("Kullanıcıdan alınan saçılma değerlerinin kaynağını girin.");
        return (values, "Kullanıcı verisi", ScatteringSource.Trim());
    }

    private static string DescribeLayer(LayerViewModel l)
    {
        if (l.IsPorous) return $"Gözenekli, {l.PorousModelName}, akış özdirenci {l.FlowResistivity} Pa·s/m²";
        if (l.IsFabric) return $"Akustik kumaş, {l.SelectedFabricPreset}, {l.FabricMountName}, yüzey direnci {l.SpecificFlowResistance} Rayl, yüzey kütlesi {l.SurfaceDensity:G6} kg/m². Kaynak: {l.FabricSourceLabel}";
        if (l.UsesCustomOpenings) return $"Özel DXF, {l.CustomOpeningCount} açıklık, %{l.OpenAreaRatio:F2} boşluk, hidrolik çap dağılımı";
        if (l.IsPerforated) return $"Delikli, {l.HolePatternName}, {l.HoleSpacing:F1} mm aks, %{l.OpenAreaRatio:F1} boşluk, {l.HoleDiameter:F1} mm çap";
        return "Hava boşluğu";
    }

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static string ScatteringDescription(OutputSnapshot s) =>
        $"Saçılma kaynağı: {s.ScatteringKind}. {s.ScatteringReference} 63 / 125 / 250 / 500 / 1000 / 2000 / 4000 / 8000 Hz: {string.Join(" / ", s.Scattering.Select(v => v.ToString("0.###")))}.";

    [RelayCommand]
    private async Task SaveToLibraryAsync()
    {
        try
        {
            var s = CaptureOutput(await EnsureCurrentCalculationAsync());
            if (s.Bands.Length == 0) { StatusMessage = "Kütüphaneye kaydetmek için en az bir katmanı hesaba katın."; return; }
            bool update = UpdateExistingLibraryEntry && CanUpdateLibraryEntry;
            var firstLayer = Layers.FirstOrDefault();
            var material = new AcousticMaterial(update ? LibraryMaterialId : $"custom_panel_{Guid.NewGuid():N}", s.Name, s.Bands.Select(b => b.Value).ToArray(),
                s.Scattering, "Özel Tasarım", s.AbsorptionSource + " " + s.DxfSummary, s.ScatteringReference, s.ScatteringKind);
            var (saved, status) = await Task.Run(() =>
            {
                var db = _outputLibrary ?? MaterialDatabase.Instance;
                string error;
                bool committed = update ? db.TryUpdate(material, out error) : db.TryAdd(material, out error);
                if (!committed) return (false, $"Kütüphaneye kaydedilemedi: {error}");
                if (!db.TrySetFavorite(material.Id, true, out error))
                    return (true, $"“{s.Name}” kaydedildi: {db.FilePath}. Favorilere eklenemedi: {error}");
                return (true, $"“{s.Name}” kütüphaneye kaydedildi: {db.FilePath}");
            });
            if (saved && Layers.FirstOrDefault() == firstLayer) LibraryMaterialId = material.Id;
            StatusMessage = status;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (IsOutputFailure(ex)) { StatusMessage = $"Kütüphaneye kaydedilemedi: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task DownloadTemplateAsync()
    {
        if (OutputOwner is not { } window) return;
        try
        {
            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
                Title = "DXF Şablonunu Kaydet", DefaultExtension = "dxf", SuggestedFileName = "Panel_Sablonu_600x600.dxf",
                FileTypeChoices = [new FilePickerFileType("DXF") { Patterns = ["*.dxf"] }] });
            if (file == null) return;
            string path = file.TryGetLocalPath() ?? throw new IOException("Şablon için yerel bir konum seçin.");
            string target = Path.ChangeExtension(path, ".dxf");
            await WriteLocalOutputAsync(target, PanelTemplateDxfBuilder.Build600x600MillimeterTemplate());
            StatusMessage = $"DXF şablonu kaydedildi: {target}";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (IsOutputFailure(ex)) { StatusMessage = $"Şablon kaydedilemedi: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task ExportReportAsync()
    {
        if (OutputOwner is not { } window) return;
        try
        {
            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
                Title = "Akustik Tasarım Raporu Kaydet", DefaultExtension = "txt", SuggestedFileName = $"Tasarim_Raporu_{DateTime.Now:yyyyMMdd}.txt",
                FileTypeChoices = [new FilePickerFileType("Metin") { Patterns = ["*.txt"] }, new FilePickerFileType("HTML") { Patterns = ["*.html"] },
                    new FilePickerFileType("Markdown") { Patterns = ["*.md"] }] });
            if (file == null) return;
            var snapshot = CaptureOutput(await EnsureCurrentCalculationAsync());
            string report = Path.GetExtension(file.Name).ToLowerInvariant() switch {
                ".html" => RenderHtml(snapshot), ".md" => RenderMarkdown(snapshot), _ => RenderText(snapshot)
            };
            var path = file.TryGetLocalPath();
            if (path != null) await WriteLocalOutputAsync(path, report);
            else
            {
                await using var stream = await file.OpenWriteAsync();
                if (stream.CanSeek) stream.SetLength(0);
                await using var writer = new StreamWriter(stream);
                await writer.WriteAsync(report);
            }
            StatusMessage = $"“{snapshot.Name}” raporu kaydedildi: {path ?? file.Path.ToString()}";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (IsOutputFailure(ex)) { StatusMessage = $"Rapor kaydedilemedi: {ex.Message}"; }
    }

    private static bool IsOutputFailure(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or ArithmeticException;
    private static async Task WriteLocalOutputAsync(string target, string content)
    {
        string temp = Path.Combine(Path.GetDirectoryName(target)!, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try { await File.WriteAllTextAsync(temp, content); File.Move(temp, target, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private string BuildTextReport() => RenderText(CaptureOutput(CalculateCurrentForOutput()));
    private string BuildMarkdownReport() => RenderMarkdown(CaptureOutput(CalculateCurrentForOutput()));
    private string BuildHtmlReport() => RenderHtml(CaptureOutput(CalculateCurrentForOutput()));

    private static string RenderText(OutputSnapshot s)
    {
        var b = new StringBuilder().AppendLine("EYE4PRO ACOUSTICS - PANEL TASARIM RAPORU").AppendLine(s.Name)
            .AppendLine($"Tarih: {s.Date:dd.MM.yyyy HH:mm}").AppendLine().AppendLine("KATMAN YAPISI (Önden Arkaya):");
        foreach (var l in s.Layers)
            b.AppendLine($"- {l.Name}: {l.Thickness:F1} mm{(l.Included ? "" : " (hesap dışı)")}").AppendLine($"  ({l.Description})");
        b.AppendLine().AppendLine("AKUSTİK PERFORMANS:").AppendLine($"NRC:    {s.Nrc}").AppendLine($"alphaW: {s.Alpha}")
            .AppendLine($"Sınıf:   {s.Class}").AppendLine($"Helmholtz rezonansı: {s.Resonance}")
            .AppendLine().AppendLine("FREKANS BAZLI SOĞURMA KATSAYILARI (Rastgele Geliş Yaklaşımı):");
        if (s.Bands.Length == 0) b.AppendLine(EmptyFrequencyMessage);
        foreach (var (hz, alpha) in s.Bands) b.AppendLine($"{hz,5} Hz : {alpha:F2}");
        b.AppendLine().AppendLine("HESAP GÜVENİ VE VARSAYIMLAR:").AppendLine(s.AbsorptionSource)
            .AppendLine(ScatteringDescription(s)).AppendLine(s.Assumptions).AppendLine(s.GeometrySource).AppendLine(s.DxfSummary);
        if (s.DxfDetails.Length > 0) b.AppendLine("DXF kalite karar maddeleri:");
        foreach (var item in s.DxfDetails) b.AppendLine(item);
        foreach (var w in s.Warnings) b.AppendLine($"- {w}");
        return b.ToString();
    }

    private static string Md(string value) => value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
        .Replace("\\", "\\\\").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
    private static string RenderMarkdown(OutputSnapshot s)
    {
        var b = new StringBuilder().AppendLine("# EYE4PRO Acoustics - Panel Tasarım Raporu").AppendLine().AppendLine(Md(s.Name))
            .AppendLine().AppendLine($"Tarih: {s.Date:dd.MM.yyyy HH:mm}").AppendLine().AppendLine("## Akustik Performans")
            .AppendLine().AppendLine("| NRC | alphaW | Sınıf |").AppendLine("|---:|---:|:---:|").AppendLine($"| {s.Nrc} | {s.Alpha} | {s.Class} |")
            .AppendLine().AppendLine($"Helmholtz rezonansı: {s.Resonance}").AppendLine().AppendLine("## Katman Yapısı")
            .AppendLine().AppendLine("| Katman | Kalınlık | Durum | Detay |").AppendLine("|---|---:|---|---|");
        foreach (var l in s.Layers) b.AppendLine($"| {Md(l.Name)} | {l.Thickness:F1} mm | {(l.Included ? "Hesapta" : "Hesap dışı")} | {Md(l.Description)} |");
        b.AppendLine().AppendLine("## Frekans Bazlı Soğurma").AppendLine();
        if (s.Bands.Length == 0) b.AppendLine(EmptyFrequencyMessage);
        else b.AppendLine("| Frekans | α |").AppendLine("|---:|---:|");
        foreach (var (hz, alpha) in s.Bands) b.AppendLine($"| {hz} Hz | {alpha:F2} |");
        b.AppendLine().AppendLine("## Hesap Güveni ve Varsayımlar").AppendLine()
            .AppendLine($"- {Md(s.AbsorptionSource)}").AppendLine($"- {Md(ScatteringDescription(s))}").AppendLine($"- {Md(s.Assumptions)}")
            .AppendLine($"- {Md(s.GeometrySource)}").AppendLine($"- {Md(s.DxfSummary)}");
        foreach (var item in s.DxfDetails) b.AppendLine($"  {Md(item)}");
        foreach (var w in s.Warnings) b.AppendLine($"- {Md(w)}");
        return b.ToString();
    }

    private static string RenderHtml(OutputSnapshot s)
    {
        static string H(string value) => WebUtility.HtmlEncode(value);
        var b = new StringBuilder().AppendLine("<!doctype html><html lang=\"tr\"><head><meta charset=\"utf-8\"><title>Panel Tasarım Raporu</title>")
            .AppendLine("<style>body{font-family:Arial,sans-serif;margin:32px;color:#17212b}table{border-collapse:collapse;margin:16px 0}th,td{border:1px solid #cbd5df;padding:8px;text-align:left}th{background:#eef2f6}</style></head><body>")
            .AppendLine($"<h1>Panel Tasarım Raporu</h1><h2>{H(s.Name)}</h2><p>Tarih: {s.Date:dd.MM.yyyy HH:mm}</p>")
            .AppendLine($"<h2>Akustik Performans</h2><table><tr><th>NRC</th><th>alphaW</th><th>Sınıf</th></tr><tr><td>{H(s.Nrc)}</td><td>{H(s.Alpha)}</td><td>{H(s.Class)}</td></tr></table>")
            .AppendLine($"<p>Helmholtz rezonansı: {H(s.Resonance)}</p><h2>Katman Yapısı</h2><table><tr><th>Katman</th><th>Kalınlık</th><th>Durum</th><th>Detay</th></tr>");
        foreach (var l in s.Layers) b.AppendLine($"<tr><td>{H(l.Name)}</td><td>{l.Thickness:F1} mm</td><td>{(l.Included ? "Hesapta" : "Hesap dışı")}</td><td>{H(l.Description)}</td></tr>");
        b.AppendLine("</table><h2>Frekans Bazlı Soğurma</h2>");
        if (s.Bands.Length == 0) b.AppendLine($"<p>{H(EmptyFrequencyMessage)}</p>");
        else
        {
            b.AppendLine("<table><tr><th>Frekans</th><th>α</th></tr>");
            foreach (var (hz, alpha) in s.Bands) b.AppendLine($"<tr><td>{hz} Hz</td><td>{alpha:F2}</td></tr>");
            b.AppendLine("</table>");
        }
        b.AppendLine("<h2>Hesap Güveni ve Varsayımlar</h2><ul>");
        foreach (var note in new[] { s.AbsorptionSource, ScatteringDescription(s), s.Assumptions, s.GeometrySource, s.DxfSummary }.Concat(s.DxfDetails).Concat(s.Warnings))
            b.AppendLine($"<li>{H(note.TrimStart('-', ' '))}</li>");
        return b.AppendLine("</ul></body></html>").ToString();
    }
}

