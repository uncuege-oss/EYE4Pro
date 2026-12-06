using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MathNet.Numerics.LinearAlgebra;

namespace Kst.Acoustics.Core.SoundInsulation;

public static class SoundInsulationCalculator
{
    private const double C0 = 343.0;
    private const double Rho0 = 1.21;
    private const double MaxRealisticTl = 85.0;
    private const double CoincidenceRecoveryOctaves = 0.75;
    private const double MaxCoincidenceDipDb = -15.0;
    private static readonly int[] HybridTmmBands = SoundInsulationConstants.ThirdOctaveBands
        .Where(frequency => frequency < 700).ToArray();

    public static CompositeResult CalculateComposite(List<CompositeElement> elements) =>
        CalculateComposite(elements, null);

    public static CompositeResult CalculateComposite(List<CompositeElement> elements,
        IReadOnlyList<IReadOnlyDictionary<int, double>>? spectra)
    {
        if (spectra is not null && elements.Count != spectra.Count)
            throw new ArgumentException("Bileşen ve bant eğrisi sayıları eşleşmiyor.", nameof(spectra));

        var totalArea = elements.Sum(e => e.Area);
        var bands = new Dictionary<int, double>();
        var contributions = new Dictionary<int, double[]>();
        var warnings = new List<string>();
        if (elements.Count == 0)
            warnings.Add("Kompozit hesap için en az bir bileşen gerekir.");
        for (int i = 0; i < elements.Count; i++)
        {
            if (!double.IsFinite(elements[i].Area) || elements[i].Area <= 0)
                warnings.Add($"{i + 1}. bileşen ({elements[i].Assembly.Name}) için alan sonlu ve pozitif olmalıdır.");
        }
        if (!double.IsFinite(totalArea))
            warnings.Add("Toplam alan hesaplanamadı.");
        var resolved = new List<CompositeElement>(elements.Count);
        var canRate = true;
        if (warnings.Count == 0)
        {
            var curves = new IReadOnlyDictionary<int, double>[elements.Count];
            for (int i = 0; i < elements.Count; i++)
            {
                var element = elements[i];
                if (element.MeasuredSpectrum is { } measured)
                    curves[i] = measured;
                else
                {
                    var computed = element.ComputedResult ?? Calculate(element.Assembly);
                    if (spectra is not null && !ReferenceEquals(spectra[i], computed.TransmissionLossValues))
                    {
                        var supplied = new Dictionary<int, double>(spectra[i]);
                        computed = computed with { TransmissionLossValues = supplied,
                            RwRating = computed.RwRating is { IsEligible: true } ? RwRatingCalculator.Calculate(supplied) : computed.RwRating };
                    }
                    element = element with { ComputedResult = computed };
                    curves[i] = computed.TransmissionLossValues;
                    var label = $"{i + 1}. bileşen ({element.Assembly.Name})";
                    warnings.AddRange(computed.Warnings.Select(warning => $"{label} · {warning}"));
                    if (computed.IsPreview || computed.RwRating is null or { IsEligible: false })
                    {
                        canRate = false;
                        warnings.Add($"{label} tek sayı derecelendirmesine uygun olmadığı için kompozit Rw, STC ve OITC verilemez.");
                    }
                }
                resolved.Add(element);
            }
            var missing = new List<int>();
            foreach (int frequency in SoundInsulationConstants.ThirdOctaveBands)
            {
                var losses = curves.Select(s => s.TryGetValue(frequency, out var value) ? value : double.NaN).ToArray();
                if (losses.Any(value => !double.IsFinite(value) || value < 0))
                {
                    missing.Add(frequency);
                    continue;
                }

                // Aynı ağırlıklı ortalama, yüksek kayıplarda üstel alt taşmayı önlemek için ölçeklenir.
                var minLoss = losses.Min();
                var powers = losses.Select((loss, i) => Math.Exp(
                    Math.Log(elements[i].Area) - Math.Log(totalArea) - (loss - minLoss) * Math.Log(10) / 10)).ToArray();
                var power = powers.Sum();
                if (!double.IsFinite(power) || power <= 0)
                {
                    missing.Add(frequency);
                    continue;
                }
                bands[frequency] = Math.Max(0, minLoss - 10 * Math.Log10(power));
                contributions[frequency] = powers.Select(value => value / power).ToArray();
            }
            if (missing.Count > 0)
                warnings.Add($"En az bir bileşende geçerli değer bulunmayan bantlar ({string.Join(", ", missing)} Hz) hesaplanamadı.");
        }

        var rating = canRate ? RwRatingCalculator.Calculate(bands) : new RwRatingResult(0, 0, 0, []) { IsEligible = false };
        return new CompositeResult(resolved.Count == 0 ? [.. elements] : resolved, bands, rating,
            double.IsFinite(totalArea) && totalArea > 0 ? totalArea : 0)
        {
            Warnings = warnings,
            ContributionShares = contributions
        };
    }

    public static SoundInsulationResult Calculate(WallAssembly assembly, bool preview = false,
        CancellationToken cancellationToken = default) =>
        CalculateWithOverlay(assembly, false, preview, cancellationToken).Result;

    public static (SoundInsulationResult Result, SoundInsulationResult? Overlay) CalculateWithOverlay(
        WallAssembly assembly, bool overlay, bool preview = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        cancellationToken.ThrowIfCancellationRequested();
        assembly = assembly.Snapshot();
        var errors = Validate(assembly);
        if (errors.Count > 0)
            return (new SoundInsulationResult(assembly, [], errors, ReliabilityScore: 0) { IsPreview = preview }, null);

        var leaves = GroupLeaves(assembly);
        var resonances = GetResonanceFrequencies(leaves);
        var critical = GetCriticalFrequencies(leaves);
        var empiricalCapped = new List<int>();
        var empirical = assembly.Method != CalculationMethod.TMM
            ? CalculateEmpiricalBands(assembly, leaves, resonances, preview, empiricalCapped, cancellationToken)
            : null;
        var limitedBands = new List<int>();
        Dictionary<int, double>? tmm = null;
        if (assembly.Method == CalculationMethod.Hybrid && !overlay)
            tmm = TransferMatrixCalculator.CalculateBands(assembly, HybridTmmBands, preview, cancellationToken, out limitedBands);
        else if (assembly.Method == CalculationMethod.TMM || overlay)
            tmm = TransferMatrixCalculator.Calculate(assembly, preview, cancellationToken, out limitedBands);
        if (tmm is not null)
        {
            foreach (var frequency in tmm.Where(pair => !double.IsFinite(pair.Value) || pair.Value < 0)
                .Select(pair => pair.Key).ToArray())
                tmm.Remove(frequency);
        }
        var bands = assembly.Method switch
        {
            CalculationMethod.TMM => tmm!,
            CalculationMethod.Hybrid => BlendBands(tmm!, empirical!),
            _ => empirical!
        };

        SoundInsulationResult MakeResult(WallAssembly design, Dictionary<int, double> values)
        {
            var warnings = new List<string>();
            var quality = new List<string>();
            double score = 100;
            void Deduct(int amount, string reason)
            {
                score -= amount;
                quality.Add($"−{amount} · {reason}");
            }
            if (design.Method == CalculationMethod.TMM) Deduct(10, "TMM model varsayımları");
            if (design.Method == CalculationMethod.Hybrid) Deduct(5, "Hibrit model varsayımları");
            bool isGlazing = GlazingReference.IsGlassAssembly(design);
            var reference = isGlazing ? GlazingReference.Match(design) : null;
            if (isGlazing)
            {
                warnings.Add("Cam eğrisi model tahminidir. Panel boyutu, çevre mesnetleri, sızdırmazlık ve montaj sönümü tanımlanmadı.");
                Deduct(10, "Cam panel boyutu ve montaj kayıpları doğrulanmadı");
            }
            if (preview)
                warnings.Add("Önizleme eğrisi. Tek sayı değerlendirmesi için tam hesabı çalıştırın.");
            if (leaves.Count == 0)
            {
                warnings.Add("Masif yaprak bulunmuyor. Eğri yalnız gözenekli malzeme örneğini gösterir.");
                Deduct(45, "Masif yaprak yok");
            }
            if (leaves.Count > 2)
            {
                warnings.Add(design.Method == CalculationMethod.TMM
                    ? "Üç veya daha fazla yaprak (Triple Leaf). Gösterilen rezonanslar eşdeğer kütle ve hava yayı modelinden hesaplanır."
                    : "Üç veya daha fazla yaprak (Triple Leaf). Ampirik bölüm iç yaprağın kütlesini ve hava yaylarını kullanır. İç yaprağın eğilme rijitliği ile sönümü frekans eğrisine girmez. İç levha malzemesi karşılaştırmaları için tam TMM seçin.");
                Deduct(design.Method == CalculationMethod.TMM ? 5 : 20, "Çok yapraklı sistem yaklaşımı");
            }
            if (HasBridge(design))
            {
                if (design.Method == CalculationMethod.TMM)
                {
                    warnings.Add("TMM mekanik köprü iletimini hesaplamaz. Bağlantı ve dikme aralığı bu eğriye etki etmez.");
                    Deduct(10, "Mekanik köprü TMM dışında");
                }
                else if (design.Method == CalculationMethod.Hybrid)
                {
                    warnings.Add("Mekanik köprüleme 300 Hz'e kadar uygulanmaz. 300–700 Hz arasında ampirik katkıyla artar ve 700 Hz'den itibaren tam uygulanır.");
                    Deduct(5, "Mekanik köprü kısmi bant kapsamında");
                }
            }
            else if (!string.Equals(design.ConnectionType, "None", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(leaves.Count < 2 ? "Mekanik köprüleme için en az iki ayrı yaprak gerekir."
                    : "Dikme aralığı sıfır olduğu için mekanik köprüleme kapalı.");
            }
            if (design.Method == CalculationMethod.Hybrid)
                warnings.Add("Hibrit yöntem 300 Hz'e kadar TMM, 700 Hz'den itibaren ampirik hesap kullanır.");
            var limited = limitedBands.Where(f => design.Method == CalculationMethod.TMM ||
                (design.Method == CalculationMethod.Hybrid && f < 700)).ToArray();
            if (limited.Length > 0)
            {
                warnings.Add($"TMM örnekleme üst sınırına ulaşılan bantlar: {string.Join(", ", limited)} Hz. Dar rezonanslarda sayısal belirsizlik artabilir.");
                Deduct(5, "TMM örnekleme sınırı");
            }
            var tmmLimits = (tmm ?? []).Where(pair => pair.Value >= TransferMatrixCalculator.MaximumReportedLoss &&
                (design.Method == CalculationMethod.TMM || design.Method == CalculationMethod.Hybrid && pair.Key < 700))
                .Select(pair => pair.Key).ToArray();
            var empiricalLimits = empiricalCapped.Where(f => design.Method == CalculationMethod.Empirical ||
                design.Method == CalculationMethod.Hybrid && f > 300).ToArray();
            if (tmmLimits.Length > 0)
                warnings.Add($"TMM raporlama sınırı {TransferMatrixCalculator.MaximumReportedLoss:F0} dB: {string.Join(", ", tmmLimits)} Hz.");
            if (empiricalLimits.Length > 0)
                warnings.Add($"Ampirik raporlama sınırı {MaxRealisticTl:F0} dB: {string.Join(", ", empiricalLimits)} Hz.");
            var capped = empiricalLimits.Concat(tmmLimits).Distinct().Order().ToArray();
            if (capped.Length > 0)
            {
                warnings.Add("İşaretli bantlar raporlama sınırında. Tek sayı değerleri sınırlandırılmış eğriye dayanır.");
                Deduct(5, "Raporlama sınırına ulaşan bantlar");
            }
            if (design.Method != CalculationMethod.TMM &&
                (design.Layers.TakeWhile(layer => layer.IsAirGap).Any(layer => layer.HasPorousFill) ||
                 design.Layers.Reverse().TakeWhile(layer => layer.IsAirGap).Any(layer => layer.HasPorousFill)))
                warnings.Add("Yaprakların dışındaki gözenekli kaplamalar ampirik kavite hesabına dahil edilmez.");
            if (design.Method != CalculationMethod.Empirical &&
                leaves.Any(leaf => leaf.Parts.Count > 1))
            {
                warnings.Add("Bitişik elastik katılar TMM'de izotrop ve tam bağlı kabul edilir.");
                if (leaves.Any(leaf => leaf.Parts.Count > 1 && leaf.Parts.Any(part => part.Layer.Material.YoungModulus == 0)))
                    warnings.Add("Elastik modülü eksik bitişik katmanda kayma aktarımı yaklaşık temsil edilir.");
            }
            var missing = SoundInsulationConstants.ThirdOctaveBands.Where(f => !values.ContainsKey(f)).ToArray();
            if (missing.Length > 0)
            {
                warnings.Add($"Sayısal yakınsama veya pasiflik sınırı nedeniyle şu bantlar hesaplanamadı: {string.Join(", ", missing)} Hz.");
                Deduct(25, "Eksik frekans bantları");
            }
            var countedSources = new HashSet<(string Id, string Source, string Reference, string Reliability)>();
            var missingElastic = new HashSet<string>();
            var missingFlow = new HashSet<string>();
            var missingLengths = new HashSet<string>();
            for (int i = 0; i < design.Layers.Count; i++)
            {
                var layer = design.Layers[i];
                var material = layer.Material;
                if (layer.IsAirGap && !layer.HasPorousFill) continue;
                string identity = string.IsNullOrWhiteSpace(material.Id) ? material.Name : material.Id;
                if (countedSources.Add((identity, material.Source, material.Reference, material.Reliability)))
                {
                    if (string.Equals(material.Source, "Estimated", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(material.Source, "Tahmini", StringComparison.OrdinalIgnoreCase))
                        Deduct(5, $"{material.Name} · tahmini kaynak");
                    if (string.Equals(material.Reliability, "Düşük", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(material.Reliability, "Low", StringComparison.OrdinalIgnoreCase))
                        Deduct(8, $"{material.Name} · düşük veri güvenilirliği");
                    else if (string.Equals(material.Reliability, "Orta", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(material.Reliability, "Medium", StringComparison.OrdinalIgnoreCase))
                        Deduct(3, $"{material.Name} · orta veri güvenilirliği");
                }
                if (!layer.IsAirGap && material.YoungModulus == 0 && missingElastic.Add(identity))
                {
                    Deduct(8, $"{material.Name} · eksik elastik modül");
                    warnings.Add($"{i + 1}. katman ({material.Name}): elastik modül eksik. Kütle yaklaşımı kullanıldı.");
                }
                if (!layer.HasPorousFill)
                    continue;
                if (material.FlowResistivity == 0 && missingFlow.Add(identity))
                {
                    Deduct(12, $"{material.Name} · eksik akış özdirenci");
                    warnings.Add($"{i + 1}. katman ({material.Name}): akış özdirenci eksik. Varsayılan 1.000 Pa·s/m² kullanıldı.");
                }
                if (design.Method != CalculationMethod.Empirical &&
                    (material.ViscousLengthUm == 0 || material.ThermalLengthUm == 0) && missingLengths.Add(identity))
                {
                    Deduct(3, $"{material.Name} · tahmini JCA uzunluğu");
                    warnings.Add($"{i + 1}. katman ({material.Name}): eksik JCA karakteristik uzunlukları tahmin edildi.");
                }
            }
            var rating = preview || leaves.Count == 0 ? null : RwRatingCalculator.Calculate(values);
            var glazingAssessment = (Mismatch: false, Status: string.Empty);
            if (isGlazing)
            {
                glazingAssessment = preview
                    ? (false, "Cam önizlemesi. Referans karşılaştırması için tam hesap gerekir.")
                    : reference?.Assess(values, rating) ?? (false, "Bu cam düzeni için eşleşen ürün referansı yok. Model tahmini montaj ve ürün ölçümüyle doğrulanmalıdır.");
                if (glazingAssessment.Mismatch)
                {
                    warnings.Add(glazingAssessment.Status);
                    Deduct(20, "Cam modelinin yayımlı referanstan bant veya derece sapması");
                }
            }
            return new SoundInsulationResult(design, values, warnings, resonances.FirstOrDefault(), critical,
                rating, Math.Max(0, score))
            {
                IsPreview = preview, IsGlazing = isGlazing, GlazingReference = reference,
                GlazingValidity = glazingAssessment.Status, HasGlazingReferenceMismatch = glazingAssessment.Mismatch,
                CappedBands = capped, QualityFactors = quality,
                ResonanceFrequencies = resonances
            };
        }

        var result = MakeResult(assembly, bands);
        var overlaid = overlay && assembly.Method != CalculationMethod.TMM
            ? MakeResult(assembly with { Method = CalculationMethod.TMM }, tmm!)
            : null;
        return (result, overlaid);
    }

    private static List<string> Validate(WallAssembly assembly)
    {
        var errors = new List<string>();
        if (assembly.Layers.Count == 0)
            errors.Add("Sistemde katman bulunamadı.");
        if (!Enum.IsDefined(assembly.Method))
            errors.Add("Hesap yöntemi geçersiz.");
        if (!double.IsFinite(assembly.StudSpacing) || assembly.StudSpacing < 0)
            errors.Add("Dikme aralığı negatif veya sonlu olmayan bir değer olamaz.");
        else if (HasBridge(assembly) && assembly.Method != CalculationMethod.TMM &&
                 (assembly.StudSpacing < 0.2 || assembly.StudSpacing > 1.2))
            errors.Add("Mekanik köprü modeli için dikme aralığı 200–1.200 mm olmalıdır. 0 mm bağlantıyı kapatır.");
        if (!new[] { "None", "Direct", "ResilientChannel", "Clips" }.Contains(
            assembly.ConnectionType, StringComparer.OrdinalIgnoreCase))
            errors.Add("Bağlantı türü geçersiz.");
        if (assembly.Layers.Count > 0 && assembly.Layers.All(layer => layer.IsAirGap) &&
            !(assembly.Method == CalculationMethod.TMM && assembly.Layers.Any(layer => layer.HasPorousFill)))
            errors.Add("Sistemde masif (kütleli) katman bulunamadı.");
        for (int i = 0; i < assembly.Layers.Count; i++)
        {
            var layer = assembly.Layers[i];
            var m = layer.Material;
            var label = $"{i + 1}. katman ({m?.Name})";
            if (m is null || !double.IsFinite(layer.Thickness) || layer.Thickness <= 0)
            {
                errors.Add($"{label}: malzeme ve pozitif, sonlu kalınlık gerekir.");
                continue;
            }
            if (layer.HasPorousFill && !layer.IsAirGap)
                errors.Add($"{label}: gözenekli dolgu bir boşluk katmanı olmalıdır.");
            if (!double.IsFinite(layer.SurfaceMass) || m.Density < 0)
                errors.Add($"{label}: yoğunluk ve katman kütlesi sonlu olmalıdır.");
            if (!layer.IsAirGap && (!(m.Density > 0) ||
                !double.IsFinite(m.YoungModulus) || m.YoungModulus < 0 ||
                !double.IsFinite(m.PoissonRatio) || m.PoissonRatio <= -1 || m.PoissonRatio >= 0.5 ||
                !double.IsFinite(m.LossFactor) || m.LossFactor < 0))
                errors.Add($"{label}: yoğunluk veya elastik özellikler geçersiz.");
            if (layer.HasPorousFill && (!double.IsFinite(m.FlowResistivity) || m.FlowResistivity < 0 ||
                !(m.Porosity > 0 && m.Porosity <= 1) || !double.IsFinite(m.Tortuosity) || m.Tortuosity < 1 ||
                !double.IsFinite(m.ViscousLengthUm) || m.ViscousLengthUm < 0 ||
                !double.IsFinite(m.ThermalLengthUm) || m.ThermalLengthUm < 0))
                errors.Add($"{label}: gözenekli malzeme parametreleri geçersiz.");
        }
        if (!double.IsFinite(assembly.TotalThickness))
            errors.Add("Toplam kalınlık sonlu olmalıdır.");
        return errors;
    }

    private static Dictionary<int, double> BlendBands(Dictionary<int, double> tmm, Dictionary<int, double> empirical)
    {
        var merged = new Dictionary<int, double>();
        foreach (int frequency in SoundInsulationConstants.ThirdOctaveBands)
        {
            if (frequency <= 300)
            {
                if (tmm.TryGetValue(frequency, out var value)) merged[frequency] = value;
            }
            else if (frequency >= 700)
            {
                if (empirical.TryGetValue(frequency, out var value)) merged[frequency] = value;
            }
            else if (tmm.TryGetValue(frequency, out var low) && empirical.TryGetValue(frequency, out var high))
            {
                double t = (frequency - 300) / 400.0;
                double weight = t * t * (3 - 2 * t);
                merged[frequency] = (1 - weight) * low + weight * high;
            }
        }
        return merged;
    }

    private sealed record Leaf(List<(SoundInsulationLayer Layer, int Index)> Parts, double CavityAfter, double FillAfter,
        double FillEffectAfter)
    {
        public double Mass { get; } = Parts.Sum(part => part.Layer.SurfaceMass);
        public (double Rigidity, double LossFactor) Bending { get; } = BondedBending(Parts);
        public double CriticalFrequency => Bending.Rigidity > 0
            ? C0 * C0 / (2 * Math.PI) * Math.Sqrt(Mass / Bending.Rigidity) : 0;
    }

    // Unit-width cylindrical bending, isotropic perfectly bonded layers.
    // Extensional-stiffness neutral axis, then the parallel-axis integral of E/(1-nu²).
    private static (double Rigidity, double LossFactor) BondedBending(List<(SoundInsulationLayer Layer, int Index)> parts)
    {
        double z = 0, area = 0, firstMoment = 0;
        foreach (var (layer, _) in parts)
        {
            var m = layer.Material;
            double axial = m.YoungModulus / (1 - m.PoissonRatio * m.PoissonRatio) * layer.Thickness;
            firstMoment += axial * (z + layer.Thickness / 2);
            area += axial;
            z += layer.Thickness;
        }
        if (area <= 0) return (0, 0);
        double neutralAxis = firstMoment / area, rigidity = 0, lossRigidity = 0;
        z = 0;
        foreach (var (layer, _) in parts)
        {
            var m = layer.Material;
            double t = layer.Thickness, offset = z + t / 2 - neutralAxis;
            double bending = m.YoungModulus / (1 - m.PoissonRatio * m.PoissonRatio) * t * (t * t / 12 + offset * offset);
            rigidity += bending;
            lossRigidity += m.LossFactor * bending;
            z += t;
        }
        return (rigidity, lossRigidity / rigidity);
    }

    private static List<Leaf> GroupLeaves(WallAssembly assembly)
    {
        var leaves = new List<Leaf>();
        List<(SoundInsulationLayer Layer, int Index)> parts = [];
        double depth = 0, filled = 0, effect = 0;
        for (int i = 0; i < assembly.Layers.Count; i++)
        {
            var layer = assembly.Layers[i];
            if (layer.IsAirGap)
            {
                if (parts.Count == 0) continue;
                depth += layer.Thickness;
                if (layer.HasPorousFill)
                {
                    filled += layer.Thickness;
                    var material = layer.Material;
                    var flow = Math.Max(material.FlowResistivity, 1000.0);
                    var factor = Math.Sqrt(material.Porosity / material.Tortuosity);
                    effect += layer.Thickness * Math.Clamp((1.5 + 2 * Math.Log10(flow / 5000)) * factor, 0, 6);
                }
                continue;
            }

            if (depth > 0)
            {
                leaves.Add(new Leaf(parts, depth, filled, effect));
                parts = [];
                depth = filled = effect = 0;
            }
            if (parts.Count > 0 && SameSolid(parts[^1].Layer.Material, layer.Material))
            {
                var last = parts[^1];
                parts[^1] = (last.Layer with { Thickness = last.Layer.Thickness + layer.Thickness }, last.Index);
            }
            else
                parts.Add((layer, i + 1));
        }
        if (parts.Count > 0)
            leaves.Add(new Leaf(parts, 0, 0, 0));
        return leaves;
    }

    internal static bool SameSolid(SoundInsulationMaterial a, SoundInsulationMaterial b) =>
        a.Density == b.Density && a.YoungModulus == b.YoungModulus &&
        a.PoissonRatio == b.PoissonRatio && a.LossFactor == b.LossFactor;

    private static double[] GetResonanceFrequencies(List<Leaf> leaves)
    {
        int count = leaves.Count - 1;
        if (count < 1)
            return [];
        if (count == 1)
        {
            double frequency = Math.Sqrt(Rho0 * C0 * C0 / leaves[0].CavityAfter *
                (1 / leaves[0].Mass + 1 / leaves[1].Mass)) / (2 * Math.PI);
            return double.IsFinite(frequency) && frequency > 0 ? [frequency] : [];
        }

        // B Bᵀ: her satır bir hava yayının kütle-normalize bağlantısıdır.
        // Rijit öteleme modu dışarıda kalır; pozitif özdeğerler açısal frekansın karesidir.
        var springs = leaves.Take(count).Select(leaf => Rho0 * C0 * C0 / leaf.CavityAfter).ToArray();
        var matrix = Matrix<double>.Build.Dense(count, count);
        for (int i = 0; i < count; i++)
        {
            matrix[i, i] = springs[i] * (1 / leaves[i].Mass + 1 / leaves[i + 1].Mass);
            if (i + 1 < count)
                matrix[i, i + 1] = matrix[i + 1, i] =
                    -Math.Sqrt(springs[i] * springs[i + 1]) / leaves[i + 1].Mass;
        }
        if (matrix.Enumerate().Any(value => !double.IsFinite(value)))
            return [];
        return matrix.Evd(Symmetricity.Symmetric).EigenValues
            .Where(value => value.Real > 0 && double.IsFinite(value.Real))
            .Select(value => Math.Sqrt(value.Real) / (2 * Math.PI)).Order().ToArray();
    }

    private static Dictionary<string, double> GetCriticalFrequencies(List<Leaf> leaves)
    {
        var result = new Dictionary<string, double>();
        for (int i = 0; i < leaves.Count; i++)
        {
            var leaf = leaves[i];
            var frequency = leaf.CriticalFrequency;
            if (double.IsFinite(frequency) && frequency > 0)
            {
                string label = leaf.Parts.Count == 1 ? leaf.Parts[0].Layer.Material.Name : "tam bağlı bileşik levha";
                result.Add($"{i + 1}. yaprak · {label}", frequency);
            }
        }
        return result;
    }

    private static Dictionary<int, double> CalculateEmpiricalBands(WallAssembly assembly, List<Leaf> leaves,
        IReadOnlyList<double> resonances, bool preview, List<int> capped, CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, double>();
        if (leaves.Count == 0)
            return result;
        var totalMass = leaves.Sum(leaf => leaf.Mass);
        var depth = leaves.Sum(leaf => leaf.CavityAfter);
        var fillFraction = depth > 0 ? leaves.Sum(leaf => leaf.FillAfter) / depth : 0;
        var fillEffect = depth > 0 ? leaves.Sum(leaf => leaf.FillEffectAfter) / depth : 0;
        double PointLoss(double frequency) => leaves.Count == 1
            ? CalculateLeafGroupTL(leaves[0], frequency)
            : CalculateMultiLeafTL(assembly, leaves, frequency, totalMass, depth, fillFraction, fillEffect, resonances);
        foreach (int frequency in SoundInsulationConstants.ThirdOctaveBands)
        {
            cancellationToken.ThrowIfCancellationRequested();
            double loss = preview ? PointLoss(frequency) : AverageEmpiricalBand(frequency, PointLoss);
            if (double.IsFinite(loss) && loss >= 0)
            {
                if (loss >= MaxRealisticTl) capped.Add(frequency);
                result.Add(frequency, Math.Min(MaxRealisticTl, loss));
            }
        }
        return result;
    }

    private static double AverageEmpiricalBand(int frequency, Func<double, double> pointLoss)
    {
        var (lower, upper) = SoundInsulationConstants.ThirdOctaveEdges(frequency);
        // Smooth plate and resonance functions are inexpensive. Composite Simpson averages transmitted power.
        const int intervals = 32;
        double sum = 0;
        for (int i = 0; i <= intervals; i++)
        {
            double loss = pointLoss(lower + (upper - lower) * i / intervals);
            if (!double.IsFinite(loss) || loss < 0) return double.NaN;
            int weight = i == 0 || i == intervals ? 1 : i % 2 == 0 ? 2 : 4;
            sum += weight * Math.Pow(10, -loss / 10);
        }
        return Math.Max(0, -10 * Math.Log10(sum / (3 * intervals)));
    }

    private static double CalculateLeafGroupTL(Leaf leaf, double f)
    {
        double massTL = CalculateMassLaw(leaf.Mass, f);
        double fc = leaf.CriticalFrequency;

        // Kritik frekans yoksa (elastik veri yok / poröz katman) saf kütle kanunu.
        if (fc <= 0 || f < fc * 0.5)
        {
            return massTL;
        }

        // Coincidence çukur derinliği (Bies & Hansen): R(fc) ≈ R_mass + 10·log10(η) + 5, negatif.
        double eta = Math.Clamp(leaf.Bending.LossFactor, 1e-4, 0.5);
        double dipDepth = Math.Max(MaxCoincidenceDipDb, 10 * Math.Log10(eta) + 5.0);

        if (f < fc)
        {
            // fc'ye yaklaşırken kütle kanunundan çukura yumuşak geçiş (0.5·fc → fc).
            double t = Math.Clamp((f - fc * 0.5) / (fc * 0.5), 0, 1);
            double w = t * t * (3 - 2 * t); // smoothstep
            return Math.Max(8.0, massTL + w * dipDepth);
        }

        // f ≥ fc : çukurdan kütle-kanunu(f) + sınırlı plateau'ya yumuşak toparlanma.
        // ESKİ HATA: sabit plateauTL(fc) + 10·oktav → kütle kanununu sınırsız aşıyordu
        // (200mm beton 5000 Hz'de 100 dB). Artık massLaw(f)'e çapalı, sınırlı.
        double plateauExcess = Math.Clamp(10 * Math.Log10(eta) + 15.0, 0.0, 6.0);
        double octavesAbove = Math.Log2(f / fc);
        double tu = Math.Clamp(octavesAbove / CoincidenceRecoveryOctaves, 0, 1);
        double wu = tu * tu * (3 - 2 * tu); // smoothstep
        double delta = (1 - wu) * dipDepth + wu * plateauExcess;
        return Math.Max(8.0, massTL + delta);
    }

    private static double CalculateMassLaw(double ms, double f)
    {
        if (ms <= 0 || f <= 0) return 0;
        // Random incidence mass law (Field approximation): R = 20 log10(ms * f) - 47
        return Math.Max(0, 20 * Math.Log10(ms * f) - 47);
    }

    private static double CalculateMultiLeafTL(WallAssembly assembly, List<Leaf> leaves, double f,
        double totalMass, double depth, double fillFraction, double fillEffect, IReadOnlyList<double> resonances)
    {
        var first = leaves[0];
        var last = leaves[^1];
        double effectiveFrequency = Math.Min(f, C0 / (2 * Math.PI * depth));
        double fillBonus = resonances.Count > 0
            ? fillEffect * Math.Clamp(Math.Log2(f / resonances[0]), 0, 2) / 2 : 0;
        double cavityGain = 20 * Math.Log10(Math.Max(effectiveFrequency * depth, 1e-9)) - 19;
        double outerLoss = CalculateLeafGroupTL(first, f) + CalculateLeafGroupTL(last, f);
        double baseline = Math.Max(CalculateMassLaw(totalMass, f), outerLoss + cavityGain + fillBonus - (leaves.Count > 2 ? 6 : 0));

        // Ayrı rezonanslar ortak düşük frekans yaklaşımında Gauss çentikleriyle temsil edilir.
        var dip = resonances.Sum(mode =>
        {
            var octaves = Math.Log2(f / mode);
            return (12 - 5 * fillFraction) * Math.Exp(-octaves * octaves / (2 * 0.30 * 0.30));
        });
        double idealLoss = Math.Max(0, baseline - dip);
        if (!HasBridge(assembly))
            return idealLoss;

        double bridgeLoss = CalculateBridgeTL(assembly, first.Mass, last.Mass, f);
        double totalTau = Math.Pow(10, -idealLoss / 10) + Math.Pow(10, -bridgeLoss / 10);
        return totalTau > 1 + 1e-12 ? double.NaN : Math.Max(0, -10 * Math.Log10(totalTau));
    }

    private static bool HasBridge(WallAssembly assembly) => assembly.Layers.Count > 2 && assembly.IsDoubleWall &&
        assembly.StudSpacing > 0 && !string.Equals(assembly.ConnectionType, "None", StringComparison.OrdinalIgnoreCase);

    private static double CalculateBridgeTL(WallAssembly assembly, double m1, double m2, double f)
    {
        double baseBridge = 20 * Math.Log10(f * (m1 + m2)) - 50;
        // Birim genişlikteki eş köprülerin sayısı 1/aralık ile değişir.
        double spacingFactor = 10 * Math.Log10(assembly.StudSpacing / 0.6);
        double offset = assembly.ConnectionType.ToUpperInvariant() switch
        {
            "DIRECT" => 6,
            "RESILIENTCHANNEL" => 16,
            "CLIPS" => 24,
            _ => 0
        };
        return baseBridge + offset + spacingFactor;
    }
}
