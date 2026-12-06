using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using System.Text;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.Projects;
using Kst.Acoustics.Core.Simulation;

namespace Kst.Acoustics.App.ViewModels;

public sealed partial class ProjectWindowViewModel
{
    public string ReportFullText
    {
        get => _reportFullText;
        private set => SetProperty(ref _reportFullText, value);
    }
    private string _reportFullText = "Simülasyon sonuçları üretildikten sonra rapor oluşturulur.";

    private bool _canExportGeneratedReport;
    private bool CanExportReport() => _canExportGeneratedReport && HasCurrentSimulationResult && LastResult?.Parameters.IsPreview == false;

    private void SetReportExportable(bool value)
    {
        _canExportGeneratedReport = value;
        ExportReportCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    public void GenerateReport()
    {
        SetReportExportable(false);
        if (_lastResult == null)
        {
            ReportFullText = "Lütfen önce bir simülasyon çalıştırın.";
            return;
        }

        if (IsSimulationResultStale || _lastResult.IsStale || _lastResult.Parameters.IsPreview)
        {
            var reason = _lastResult.IsStale || IsSimulationResultStale
                ? $"ESKİ — {_lastResult.StaleReason ?? "girdiler değişti"}"
                : "HIZLI ÖNİZLEME";
            ReportFullText = $"Sonuç Durumu: {reason}\nHesap zamanı: {_lastResult.ComputedAt.ToLocalTime():dd.MM.yyyy HH:mm}\nUygunluk için güncel ayarlarla rapor hesabını çalıştırın.";
            return;
        }
        var sb = new StringBuilder();
        var criteria = RoomTypeRegistry.All.FirstOrDefault(c => c.Type == _project.SelectedRoomType) ?? RoomTypeRegistry.All[0];
        var (minRt, maxRt) = criteria.GetTargetRtMid(RoomVolume);

        sb.AppendLine("================================================================");
        sb.AppendLine("                EYE4PRO ACOUSTICS - ANALİZ RAPORU               ");
        sb.AppendLine("================================================================");
        sb.AppendLine($"Proje Adı:  {_project.Name}");
        sb.AppendLine($"Hesap zamanı: {_lastResult.ComputedAt.ToLocalTime():dd.MM.yyyy HH:mm}");
        sb.AppendLine($"Salon Tipi: {criteria.DisplayName}");
        sb.AppendLine($"Hacim:      {RoomVolume:F1} m³");
        sb.AppendLine($"Hedef RT60: {minRt:F2} - {maxRt:F2} s");
        sb.AppendLine($"Sonuç İzi:  {(_lastResult.InputFingerprint ?? "Eski sürümde kaydedilmemiş")}");
        sb.AppendLine($"Sonuç Durumu: {(IsSimulationResultStale ? "ESKİ — girdiler değişti" : "Güncel")}");
        if (IsSimulationResultStale && !string.IsNullOrWhiteSpace(_lastResult.StaleReason))
            sb.AppendLine($"Eskime Nedeni: {_lastResult.StaleReason}");
        sb.AppendLine("----------------------------------------------------------------");
        sb.AppendLine();

        if (_lastResult.Reliability is { } reliability)
        {
            sb.AppendLine("================================================================");
            sb.AppendLine("                    GÜVENİLİRLİK VE KALİTE KONTROLÜ             ");
            sb.AppendLine("================================================================");
            sb.AppendLine($"Güven Puanı: {reliability.ConfidenceScore:F0}/100 ({reliability.ConfidenceLabel})");
            sb.AppendLine($"Özet:        {reliability.Summary}");
            sb.AppendLine();
            sb.AppendLine("Uyarılar:");
            foreach (var warning in reliability.Warnings)
                sb.AppendLine($"- {warning}");
            sb.AppendLine();
            sb.AppendLine("Öneriler:");
            foreach (var recommendation in reliability.Recommendations)
                sb.AppendLine($"- {recommendation}");
            sb.AppendLine();
            sb.AppendLine("Yazılım Kontrolleri:");
            sb.AppendLine($"- {MaterialAuditText}");
            sb.AppendLine($"- {ConvergenceSummaryText}");
            sb.AppendLine($"- {ResultComparisonText}");
            sb.AppendLine("- Ölçüm kalibrasyonu: Yerinde Ölçüm modülünden alınan RT/C80/STI verileriyle model sapması karşılaştırılmalıdır.");
            sb.AppendLine("----------------------------------------------------------------");
            sb.AppendLine();
        }

        var allBandParams = new List<BandParameters>();
        var mids = new Dictionary<(int Source, int Receiver), double>();
        bool duplicatePair = false;

        for (var echogramIndex = 0; echogramIndex < _lastResult.Echograms.Count; echogramIndex++)
        {
            var echogram = _lastResult.Echograms[echogramIndex];
            var ap = _lastResult.ComputedParameters is { Count: > 0 } computed && echogramIndex < computed.Count
                ? computed[echogramIndex]
                : AcousticParameterCalculator.Compute(echogram, _lastResult.Parameters);
            if (!mids.TryAdd((echogram.SourceId, echogram.ReceiverId), ap.RT60_Mid)) duplicatePair = true;
            sb.AppendLine($">> KAYNAK: {echogram.SourceLabel} → ALICI: {echogram.ReceiverLabel}");
            sb.AppendLine($"   STI (ekogram tahmini): {FormatFinite(ap.STI, "F2")}");
            sb.AppendLine("   Frekans (Hz) | RT60 (s) | C80 (dB) | Ts (ms) | LF (%) ");
            sb.AppendLine("   -------------|----------|----------|---------|--------");

            foreach (var b in ap.Bands)
            {
                sb.AppendLine($"   {b.FrequencyHz,12} | {FormatFinite(b.RT60, "F2"),8} | {FormatFinite(b.C80, "F1"),8} | {FormatFinite(b.Ts, "F1"),7} | {FormatFinite(b.LF, "P0"),6}");
                allBandParams.Add(b);
            }
            sb.AppendLine();
        }

        // Ortalamalar
        sb.AppendLine("================================================================");
        sb.AppendLine("                       GENEL ORTALAMALAR                        ");
        sb.AppendLine("================================================================");
        
        var freqs = new[] { 63, 125, 250, 500, 1000, 2000, 4000, 8000 };
        var expectedPairs = (from source in SourcePoints from receiver in ReceiverPoints select (source.Id, receiver.Id)).ToHashSet();
        var covered = expectedPairs.Count(pair => mids.TryGetValue(pair, out var rt) && double.IsFinite(rt));
        var complete = !duplicatePair && expectedPairs.Count > 0 && mids.Count == expectedPairs.Count && covered == expectedPairs.Count;
        var avgRtMid = complete ? mids.Values.Average() : double.NaN;

        foreach (var f in freqs)
        {
            var bandValues = allBandParams.Where(b => b.FrequencyHz == f).ToList();
            if (bandValues.Count > 0)
            {
                var avgRt = AverageFinite(bandValues.Select(b => b.RT60));
                var avgC80 = AverageFinite(bandValues.Select(b => b.C80));
                sb.AppendLine($"{f,7} Hz Ortalama RT60: {FormatFinite(avgRt, "F2")} s, C80: {FormatFinite(avgC80, "F1")} dB");

            }
        }
        
        sb.AppendLine($"İki orta bandı geçerli kaynak–alıcı çifti: {covered}/{expectedPairs.Count}");
        sb.AppendLine("----------------------------------------------------------------");
        sb.AppendLine($"ORTALAMA RT60 (500-1k Hz): {FormatFinite(avgRtMid, "F2")} s");
        sb.AppendLine();

        // Uygunluk Kontrolü
        sb.AppendLine("================================================================");
        sb.AppendLine("                      UYGUNLUK DEĞERLENDİRMESİ                  ");
        sb.AppendLine("================================================================");
        
        if (!double.IsFinite(avgRtMid))
        {
            sb.AppendLine("DURUM: VERİ EKSİK");
            sb.AppendLine("Her kaynak–alıcı çifti için 500 Hz ve 1 kHz çınlama süreleri birlikte gerekli.");
        }
        else
        {
            bool isOk = avgRtMid >= minRt && avgRtMid <= maxRt;
            sb.AppendLine(isOk ? "DURUM: UYGUN" : "DURUM: UYGUN DEĞİL");
            sb.AppendLine($"Ortalama RT60 {avgRtMid:F2} s. Hedef aralık {minRt:F2}–{maxRt:F2} s.");
        }
        sb.AppendLine("================================================================");
        sb.AppendLine();


        ReportFullText = sb.ToString();
        SetReportExportable(complete);
    }

    [RelayCommand(CanExecute = nameof(CanExportReport))]
    private async Task ExportReport()
    {
        try
        {
            if (!CanExportReport()) return;
            var preparedReport = ReportFullText;
            var path = await PickSavePathAsync(
                "Akustik raporu kaydedin",
                $"Acoustic_Report_{SanitizeFileName(_project.Name)}.txt",
                new FilePickerFileType("Metin Raporu") { Patterns = ["*.txt"] });

            if (string.IsNullOrWhiteSpace(path))
            {
                StatusMessage = "Rapor kaydetme iptal edildi.";
                return;
            }

            if (!CanExportReport() || ReportFullText != preparedReport)
            {
                StatusMessage = "Hesap değişti. Güncel raporu yeniden seçin.";
                return;
            }
            await File.WriteAllTextAsync(path, preparedReport);
            StatusMessage = $"Rapor kaydedildi: {Path.GetFileName(path)}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Rapor kaydedilemedi: {ex.Message}";
        }
    }
    
    [RelayCommand]
    private async Task ExportGeometryDxf()
    {
        try
        {
            var path = await PickSavePathAsync(
                "DXF modeli kaydedin",
                $"Geometry_Export_{SanitizeFileName(_project.Name)}.dxf",
                new FilePickerFileType("DXF Dosyası") { Patterns = ["*.dxf"] });

            if (string.IsNullOrWhiteSpace(path))
            {
                StatusMessage = "DXF kaydetme iptal edildi.";
                return;
            }

            var exporter = new Kst.Acoustics.Core.Exporting.DxfExportService();
            exporter.Export(path, _workingSurfaces, _project.Unit);
            StatusMessage = $"DXF modeli kaydedildi: {Path.GetFileName(path)}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"DXF kaydedilemedi: {ex.Message}";
        }
    }

    private static double AverageFinite(IEnumerable<double> values)
    {
        var valid = values.Where(double.IsFinite).ToArray();
        return valid.Length == 0 ? double.NaN : valid.Average();
    }

    private static string FormatFinite(double value, string format) =>
        double.IsFinite(value) ? value.ToString(format) : "—";

    private async Task<string?> PickSavePathAsync(string title, string suggestedFileName, FilePickerFileType fileType)
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
            desktop.MainWindow is null)
            return null;

        var file = await desktop.MainWindow.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedFileName,
            FileTypeChoices = [fileType]
        });

        return file?.TryGetLocalPath();
    }
}
