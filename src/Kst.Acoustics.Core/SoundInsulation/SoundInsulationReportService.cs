using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Kst.Acoustics.Core.SoundInsulation;

public static class SoundInsulationReportService
{
    public static string GenerateTextReport(SoundInsulationResult result, CompositeResult? composite = null,
        IReadOnlyList<SoundInsulationResult>? comparisons = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var text = new StringBuilder();
        text.AppendLine("EYE4PRO ACOUSTICS — SES YALITIMI RAPORU");
        text.AppendLine($"Tarih: {DateTimeOffset.Now:dd.MM.yyyy HH:mm zzz}");
        text.AppendLine($"Sistem adı: {result.Assembly.Name}");
        text.AppendLine(result.IsPreview ? "Hesap durumu: Hızlı önizleme" : "Hesap durumu: Tam hesap");
        text.AppendLine("Bant tabloları · Özgün R tam hassasiyettedir. ISO 717-1 için 0,1 dB, "
            + "ASTM E413 STC için 1 dB kullanılır. ASTM E1332 OITC, özgün R üzerinden hesaplanır. Ondalık ayıracı noktadır.");
        WriteAssembly(text, result.Assembly);
        WriteSpectrum(text, result.TransmissionLossValues, result.CappedBands);
        WriteRating(text, result.RwRating);
        WriteModelQuality(text, result);
        var modes = result.ResonanceFrequencies.Count > 0 ? result.ResonanceFrequencies
            : result.HasMassAirMassResonance ? [result.MassAirMassResonance] : [];
        if (modes.Count > 0)
            text.AppendLine($"Kütle-hava-kütle rezonansları: {string.Join(", ", modes.Select(f => $"{f:F1} Hz"))}");
        if (result.CriticalFrequencies is { Count: > 0 })
        {
            text.AppendLine("Levha kritik frekansları");
            foreach (var (name, frequency) in result.CriticalFrequencies.OrderBy(pair => pair.Value))
                text.AppendLine($"  {name}: {frequency:F1} Hz");
        }
        foreach (var warning in result.Warnings)
            text.AppendLine($"Uyarı: {warning}");

        if (comparisons is not null)
            foreach (var comparison in comparisons)
            {
                text.AppendLine();
                text.AppendLine($"KARŞILAŞTIRMA — {comparison.Assembly.Name}");
                WriteAssembly(text, comparison.Assembly);
                WriteSpectrum(text, comparison.TransmissionLossValues, comparison.CappedBands);
                WriteRating(text, comparison.RwRating);
                WriteModelQuality(text, comparison);
                foreach (var warning in comparison.Warnings) text.AppendLine($"Uyarı: {warning}");
            }
        if (composite is not null)
        {
            text.AppendLine();
            text.AppendLine($"KOMPOZİT ALAN HESABI — {composite.TotalArea:F2} m²");
            for (int i = 0; i < composite.Elements.Count; i++)
            {
                var element = composite.Elements[i];
                text.AppendLine($"{i + 1}. {element.Assembly.Name} ({element.Area:F2} m²)");
                if (element.MeasuredSpectrum is { } spectrum)
                {
                    text.AppendLine("  Girdi: Ölçülmüş bant eğrisi");
                    text.AppendLine($"  Ölçüm kaynağı: {element.Assembly.Description}");
                    WriteSpectrum(text, spectrum);
                }
                else
                {
                    WriteAssembly(text, element.Assembly);
                    if (element.ComputedResult is { } component)
                    {
                        WriteSpectrum(text, component.TransmissionLossValues, component.CappedBands);
                        WriteModelQuality(text, component);
                    }
                }
            }
            text.AppendLine("Birleşik eğri · alan ağırlıklı doğrudan iletim");
            WriteSpectrum(text, composite.TransmissionLossValues, CompositeCappedBands(composite));
            WriteRating(text, composite.RwRating);
            if (composite.ContributionShares.Count > 0)
            {
                text.AppendLine("İletilen enerji payı (bileşen sırasıyla)");
                foreach (var (frequency, shares) in composite.ContributionShares.OrderBy(pair => pair.Key))
                    text.AppendLine($"  {frequency} Hz: {string.Join(" / ", shares.Select(share => share.ToString("P1")))}");
            }
            foreach (var warning in composite.Warnings)
                text.AppendLine($"Uyarı: {warning}");
        }

        text.AppendLine();
        text.AppendLine("Model kapsamı: Doğrudan iletim için mühendislik tahmini. Yan iletim, birleşim sızıntıları ve saha uygulaması ayrı değerlendirilir.");
        return text.ToString();
    }

    private static void WriteAssembly(StringBuilder text, WallAssembly assembly)
    {
        text.AppendLine($"  Yöntem: {MethodLabel(assembly.Method)}");
        text.AppendLine($"  Bağlantı: {ConnectionLabel(assembly.ConnectionType)}, dikme aralığı {assembly.StudSpacing * 1000:F1} mm");
        if (!string.IsNullOrWhiteSpace(assembly.TemplateName))
            text.AppendLine($"  Başlangıç şablonu: {assembly.TemplateName}");
        if (!string.IsNullOrWhiteSpace(assembly.TemplateDescription))
            text.AppendLine($"  Şablon açıklaması: {assembly.TemplateDescription}");
        if (!string.IsNullOrWhiteSpace(assembly.Description))
            text.AppendLine($"  Açıklama: {assembly.Description}");
        for (int i = 0; i < assembly.Layers.Count; i++)
        {
            var layer = assembly.Layers[i];
            var m = layer.Material;
            var kind = layer.HasPorousFill ? "Gözenekli dolgu" : layer.IsAirGap ? "Hava boşluğu" : "Masif levha";
            if (m is null)
            {
                text.AppendLine($"  {i + 1}. Malzeme bilgisi eksik | {kind} | {layer.Thickness * 1000:F1} mm");
                continue;
            }
            text.AppendLine($"  {i + 1}. {m.Name} [{m.Id}] | {kind} | {layer.Thickness * 1000:F1} mm");
            text.AppendLine($"     Yoğunluk {m.Density:G6} kg/m³ | E {m.YoungModulus:G6} Pa | ν {m.PoissonRatio:G6} | η {m.LossFactor:G6}");
            if (layer.HasPorousFill)
            {
                text.AppendLine($"     Akış özdirenci {m.FlowResistivity:G6} Pa·s/m² | Porozite {m.Porosity:G6} | Tortuozite {m.Tortuosity:G6}");
                text.AppendLine($"     JCA girilen uzunluklar Λ {Length(m.ViscousLengthUm)} | Λ′ {Length(m.ThermalLengthUm)}");
                if (assembly.Method != CalculationMethod.Empirical)
                {
                    var effective = TransferMatrixCalculator.ResolvePorousParameters(m);
                    text.AppendLine($"     JCA kullanılan değerler: σ {effective.FlowResistivity:G6} Pa·s/m² | φ {effective.Porosity:G6} | α {effective.Tortuosity:G6}");
                    text.AppendLine($"     Λ {effective.ViscousLengthMeters * 1e6:G6} µm | Λ′ {effective.ThermalLengthMeters * 1e6:G6} µm");
                }
            }
            if (m.DynamicStiffness > 0)
                text.AppendLine($"     Dinamik rijitlik {m.DynamicStiffness:G6} MN/m³ (açıklayıcı veri)");
            text.AppendLine($"     Kaynak {m.Source} | Veri güvenilirliği {m.Reliability}");
            if (!string.IsNullOrWhiteSpace(m.Manufacturer))
                text.AppendLine($"     Üretici: {m.Manufacturer}");
            if (!string.IsNullOrWhiteSpace(m.Reference))
                text.AppendLine($"     Referans: {m.Reference}");
        }
    }

    private static int[] CompositeCappedBands(CompositeResult composite) => composite.Elements
        .SelectMany(element => element.ComputedResult?.CappedBands ?? []).Distinct().ToArray();

    private static void WriteModelQuality(StringBuilder text, SoundInsulationResult model)
    {
        text.AppendLine($"Model ve veri kalitesi: {model.ReliabilityScore:F0}/100");
        foreach (string reason in model.QualityFactors) text.AppendLine($"  {reason}");
        if (model.IsGlazing) text.AppendLine($"Cam modelinin değerlendirmesi: {model.GlazingValidity}");
        if (model.GlazingReference is not { } reference) return;
        text.AppendLine($"Cam referansı: {reference.Description} · {reference.Basis}");
        text.AppendLine($"  Kaynak: {reference.SourceUrl}");
        text.AppendLine($"  Referans Rw {reference.Rw} dB" + (reference.C.HasValue
            ? $", C {reference.C} dB, Ctr {reference.Ctr} dB" : ""));
        if (model.RwRating is { IsValid: true } rating)
            text.AppendLine($"  Model − referans Rw: {rating.Rw - reference.Rw:+0;-0;0} dB");
        var octaves = GlazingReference.GetModelOctaveBands(model.TransmissionLossValues);
        foreach (var (frequency, published) in reference.OctaveBands)
            if (octaves.TryGetValue(frequency, out double predicted))
                text.AppendLine($"  {frequency} Hz oktav · Referans {published:G} dB · Model {predicted:F1} dB · "
                    + $"Fark {predicted - published:+0.0;-0.0;0.0} dB");
        if (reference.ThirdOctaveRanges.Count > 0)
        {
            text.AppendLine($"  Referans numunesinin deney aralığı · {reference.RangeNote}");
            text.AppendLine($"  Kaynak: {reference.RangeSourceUrl}");
            foreach (var (frequency, range) in reference.ThirdOctaveRanges)
                if (model.TransmissionLossValues.TryGetValue(frequency, out double predicted))
                    text.AppendLine($"  {frequency} Hz · Aralık {range.Minimum:G}–{range.Maximum:G} dB · Model {predicted:F1} dB");
        }
        if (reference.CalibratedThirdOctaveBands.Count == 0) return;
        text.AppendLine($"  Üçte bir oktav referans tahmini · {reference.CalibrationNote}");
        text.AppendLine($"  Kaynak: {reference.CalibrationSourceUrl}");
        foreach (var (frequency, calibrated) in reference.CalibratedThirdOctaveBands)
            if (model.TransmissionLossValues.TryGetValue(frequency, out double predicted))
                text.AppendLine($"  {frequency} Hz · Referans tahmini {calibrated:F1} dB · Model {predicted:F1} dB · "
                    + $"Fark {predicted - calibrated:+0.0;-0.0;0.0} dB");
    }

    private const string BandHeader = "Frekans (Hz)\tÖzgün R (dB)\tISO 717-1 R (dB)\tSTC girdi TL (dB)\tSınırlandırılmış model bandı (*)";

    private static string BandValues(int frequency, double loss, IReadOnlyCollection<int>? capped)
    {
        var culture = CultureInfo.InvariantCulture;
        string iso = frequency is >= 100 and <= 3150
            ? RwRatingCalculator.RoundBand(loss, 1).ToString("F1", culture) : "";
        string stc = frequency is >= 125 and <= 4000
            ? RwRatingCalculator.RoundBand(loss, 0).ToString("F0", culture) : "";
        return $"{frequency}\t{loss.ToString("R", culture)}\t{iso}\t{stc}\t{(capped?.Contains(frequency) == true ? "*" : "")}";
    }

    private static void WriteSpectrum(StringBuilder text, IReadOnlyDictionary<int, double> bands, IReadOnlyCollection<int>? capped = null)
    {
        text.AppendLine(BandHeader);
        foreach (var (frequency, loss) in bands.OrderBy(pair => pair.Key))
            if (double.IsFinite(loss)) text.AppendLine(BandValues(frequency, loss, capped));
    }

    public static string GenerateBandTable(SoundInsulationResult result, CompositeResult? composite = null,
        IReadOnlyList<SoundInsulationResult>? comparisons = null)
    {
        var table = new StringBuilder();
        table.AppendLine($"Eğri\tAd\tYöntem\tVeri kaynağı\tAlan (m²)\t{BandHeader}\tRw (dB)\tC (dB)\tCtr (dB)\tSTC\tOITC\tDeğerlendirme");
        void Add(string kind, string name, string method, string source, double? area,
            IReadOnlyDictionary<int, double> bands, RwRatingResult? rating, string status, IReadOnlyCollection<int>? capped = null)
        {
            static string Cell(string value)
            {
                string clean = value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                string trimmed = clean.TrimStart();
                return trimmed.Length > 0 && "=+-@".Contains(trimmed[0]) ? "'" + clean : clean;
            }
            string prefix = $"{kind}\t{Cell(name)}\t{Cell(method)}\t{Cell(source)}\t{area?.ToString("R", CultureInfo.InvariantCulture)}\t";
            string iso = rating is { IsValid: true } ? $"{rating.Rw}\t{rating.C}\t{rating.Ctr}" : "\t\t";
            foreach (var (frequency, loss) in bands.OrderBy(pair => pair.Key))
                if (double.IsFinite(loss))
                    table.AppendLine($"{prefix}{BandValues(frequency, loss, capped)}\t{iso}\t{rating?.Stc}\t{rating?.Oitc}\t{Cell(status)}");
        }

        void AddModel(string kind, string name, SoundInsulationResult model, double? area = null)
        {
            string sources = string.Join(" | ", model.Assembly.Layers.Where(layer => layer.Material is not null)
                .Select(layer => $"{layer.Material.Name} [{layer.Material.Id}] {layer.Material.Source} {layer.Material.Reference}".Trim()).Distinct());
            string status = model.IsGlazing ? model.GlazingValidity : "Model tahmini";
            if (model.RwRating is null) status += " · Tek sayı verilemez";
            Add(kind, name, MethodLabel(model.Assembly.Method), sources, area, model.TransmissionLossValues, model.RwRating, status, model.CappedBands);
        }

        AddModel("Ana sistem", result.Assembly.Name, result);
        if (comparisons is not null)
            for (int i = 0; i < comparisons.Count; i++)
                AddModel($"Karşılaştırma {i + 1}", comparisons[i].Assembly.Name, comparisons[i]);
        if (composite is not null)
        {
            for (int i = 0; i < composite.Elements.Count; i++)
            {
                var element = composite.Elements[i];
                string kind = $"Bileşen {i + 1}";
                if (element.MeasuredSpectrum is { } measured)
                    Add(kind, element.Assembly.Name, "Ölçüm", element.Assembly.Description, element.Area,
                        measured, RwRatingCalculator.Calculate(new Dictionary<int, double>(measured)), "Ölçüm bantlarından derecelendirme");
                else if (element.ComputedResult is { } model)
                    AddModel(kind, element.Assembly.Name, model, element.Area);
            }
            string status = "Bileşenlerden hesaplanan doğrudan iletim tahmini";
            if (composite.Elements.Any(e => e.ComputedResult?.HasGlazingReferenceMismatch == true))
                status += " · Cam bileşeninde referansla uyuşmazlık; sonuç karşılaştırma amaçlıdır";
            if (!composite.RwRating.IsEligible) status += " · Bileşen nedeniyle tek sayı verilemez";
            Add("Birleşik", "Kompozit", "Alan ağırlıklı doğrudan iletim", "Bileşen bantları", composite.TotalArea,
                composite.TransmissionLossValues, composite.RwRating, status, CompositeCappedBands(composite));
        }
        return table.ToString();
    }

    private static void WriteRating(StringBuilder text, RwRatingResult? rating)
    {
        if (rating is { IsValid: true })
        {
            text.AppendLine($"Rw (C; Ctr) = {rating.Rw} ({rating.C}; {rating.Ctr}) dB");
            if (rating.LimitingFrequencies.Count > 0)
                text.AppendLine($"Sınırlayıcı bantlar: {string.Join(", ", rating.LimitingFrequencies)} Hz");
        }
        else
            text.AppendLine("Rw hesaplanamadı.");
        if (rating?.MissingFrequencies is { Count: > 0 } missing)
            text.AppendLine($"Eksik ISO bantları: {string.Join(", ", missing)} Hz");
        if (rating?.InvalidFrequencies is { Count: > 0 } invalid)
            text.AppendLine($"Geçersiz ISO bantları: {string.Join(", ", invalid)} Hz");
        if (rating?.Stc is { } stc) text.AppendLine($"Tahmini STC = {stc}");
        if (rating?.Oitc is { } oitc) text.AppendLine($"Tahmini OITC = {oitc}");
    }

    private static string Length(double length) => length > 0 ? $"{length:G6} µm" : "tahmini";

    public static string MethodLabel(CalculationMethod method) => method switch
    {
        CalculationMethod.Empirical => "Ampirik",
        CalculationMethod.Hybrid => "Hibrit",
        _ => "TMM"
    };

    public static string ConnectionLabel(string type) => type switch
    {
        "None" => "Yok",
        "Direct" => "Doğrudan",
        "ResilientChannel" => "Esnek profil",
        "Clips" => "Askı klipsi",
        _ => type
    };
}
