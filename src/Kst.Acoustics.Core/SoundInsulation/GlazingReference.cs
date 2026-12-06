using System.Collections.ObjectModel;

namespace Kst.Acoustics.Core.SoundInsulation;

/// <summary>Published generic float-glass performance, kept independent of all three wave-model spectra.</summary>
public sealed record GlazingReference(string Description, int Rw, int? C, int? Ctr, string Basis,
    IReadOnlyDictionary<int, double> OctaveBands)
{
    public string SourceUrl => "https://www.kcwwindows.com/site/assets/files/1895/pilkington_optiphon_laminated_glass.pdf#page=4";
    public IReadOnlyDictionary<int, double> CalibratedThirdOctaveBands { get; private init; } = ReadOnlyDictionary<int, double>.Empty;
    public string CalibrationSourceUrl => "https://assetmanager-ws.pilkington.com/fileserver.aspx?cd=cd&cmd=get_file&ref=USA100B#page=2";
    public string CalibrationNote => "Tek düz cam, 6,35–10 mm. Pilkington 8 mm bant verisi, frekans × kalınlık benzerliği ile ölçeklendi. Yalnız örtüşen bantlar gösterilir. Montaj koşulları numuneye özgüdür.";
    public IReadOnlyDictionary<int, (double Minimum, double Maximum)> ThirdOctaveRanges { get; private init; }
        = ReadOnlyDictionary<int, (double, double)>.Empty;
    public string RangeSourceUrl => "https://www.iso.org/standard/73910.html";
    public string RangeNote => "ISO 10140-1:2021, D.4.2.2 ve Tablo D.1. Standart referans numunesi: 6/16 hava/6, alüminyum ara çıta, iç bütil ve dış polisülfür conta. Aralıklar deney düzenine aittir.";

    private static readonly int[] Octaves = [125, 250, 500, 1000, 2000, 4000];
    // ISO 10140-1:2021, Table D.1. Each pair is the observed lower/upper third-octave limit in dB.
    private static readonly IReadOnlyDictionary<int, (double Minimum, double Maximum)> ReferenceIguRanges =
        new ReadOnlyDictionary<int, (double, double)>(new Dictionary<int, (double, double)>
        {
            [100]=(20.0,25.3), [125]=(15.9,21.5), [160]=(17.9,21.1), [200]=(17.3,19.7),
            [250]=(19.7,22.9), [315]=(23.5,26.4), [400]=(27.2,29.3), [500]=(30.4,32.7),
            [630]=(33.5,35.6), [800]=(36.9,38.6), [1000]=(38.4,39.9), [1250]=(37.8,39.7),
            [1600]=(36.6,38.4), [2000]=(31.7,33.7), [2500]=(31.5,33.0), [3150]=(34.9,37.4)
        });
    private static readonly SoundInsulationMaterial FloatGlass = SoundInsulationLibrary.GetBuiltInMaterials()
        .Single(material => material.Id == "GLASS_FLOAT");

    // Pilkington Optiphon, June 2014, p.4. These EN 12758 generic product data are octave-band R values.
    // The ordering of the panes can be reversed for airborne reciprocity. 0 identifies monolithic samples.
    private static readonly Dictionary<(int, int), (int Rw, int C, int Ctr, int[] Bands)> Published = new()
    {
        [(4, 0)] = (29, -2, -3, [17, 20, 26, 32, 33, 26]),
        [(6, 0)] = (31, -2, -3, [18, 23, 30, 35, 27, 32]),
        [(8, 0)] = (32, -2, -3, [20, 24, 29, 34, 29, 37]),
        [(10, 0)] = (33, -2, -3, [23, 26, 32, 31, 32, 39]),
        [(12, 0)] = (34, 0, -2, [27, 29, 31, 32, 38, 47]),
        [(4, 4)] = (29, -1, -4, [21, 17, 25, 35, 37, 31]),
        [(6, 4)] = (32, -2, -4, [21, 20, 26, 38, 37, 39]),
        [(6, 6)] = (31, -1, -4, [20, 18, 28, 38, 34, 38]),
        [(8, 4)] = (33, -1, -4, [22, 21, 28, 38, 40, 47]),
        [(8, 6)] = (35, -2, -6, [20, 21, 33, 40, 36, 48]),
        [(10, 4)] = (35, -2, -5, [24, 21, 32, 37, 42, 43]),
        [(10, 6)] = (35, -1, -3, [24, 24, 32, 37, 37, 44])
    };

    internal static bool IsGlassAssembly(WallAssembly assembly) =>
        assembly.Layers.Any(layer => !layer.IsAirGap) &&
        assembly.Layers.Where(layer => !layer.IsAirGap).All(layer =>
            string.Equals(layer.Material.Category, "Cam", StringComparison.OrdinalIgnoreCase));

    internal static GlazingReference? Match(WallAssembly assembly)
    {
        var layers = assembly.Layers;
        if (layers.Count == 0 || layers[0].IsAirGap || layers[^1].IsAirGap ||
            assembly.StudSpacing > 0 && !string.Equals(assembly.ConnectionType, "None", StringComparison.OrdinalIgnoreCase))
            return null;

        double firstMm = 0, secondMm = 0, gapMm = 0;
        foreach (var layer in layers)
        {
            if (layer.IsAirGap)
            {
                if (layer.HasPorousFill || layer.Material.Id != "AIR" || secondMm > 0)
                    return null;
                gapMm += 1000 * layer.Thickness;
            }
            else
            {
                if (layer.Material.Id != FloatGlass.Id || !SoundInsulationCalculator.SameSolid(layer.Material, FloatGlass))
                    return null;
                if (gapMm == 0) firstMm += layer.Thickness * 1000;
                else secondMm += layer.Thickness * 1000;
            }
        }
        if (secondMm > 0 && (gapMm < 6 - 1e-7 || gapMm > 16 + 1e-7)) return null;
        var thick = Math.Max(firstMm, secondMm);
        var thin = Math.Min(firstMm, secondMm);
        if (Math.Abs(thick - Math.Round(thick)) < 1e-7 && Math.Abs(thin - Math.Round(thin)) < 1e-7 &&
            Published.TryGetValue(((int)Math.Round(thick), (int)Math.Round(thin)), out var row))
        {
            string name = thin == 0 ? $"{thick:G} mm tek düz cam" : $"{thick:G} / 6–16 mm hava / {thin:G} mm çift düz cam";
            var bands = Octaves.Select((f, i) => (f, loss: (double)row.Bands[i])).ToDictionary(p => p.f, p => p.loss);
            return new GlazingReference(name, row.Rw, row.C, row.Ctr, "EN 12758 genel ürün tablosu · Pilkington, s. 4",
                new ReadOnlyDictionary<int, double>(bands))
            {
                CalibratedThirdOctaveBands = thin == 0 ? MonolithicCalibration(thick) : ReadOnlyDictionary<int, double>.Empty,
                ThirdOctaveRanges = Math.Abs(thick-6) < 1e-7 && Math.Abs(thin-6) < 1e-7 && Math.Abs(gapMm-16) < 1e-7
                    ? ReferenceIguRanges : ReadOnlyDictionary<int, (double, double)>.Empty
            };
        }
        if (thin > 0 || thick < 4 || thick > 12) return null;
        return new GlazingReference($"{thick:G} mm tek düz cam", EstimateMonolithicRw(thick), null, null,
            "4 ve 12 mm genel ürün Rw değerlerinden yüzey kütlesinin logaritmasına göre ara tahmin (4–12 mm).",
            ReadOnlyDictionary<int, double>.Empty) { CalibratedThirdOctaveBands = MonolithicCalibration(thick) };
    }

    // Only Rw is interpolated. Octave curves, C, Ctr and STC cannot be reconstructed from a weighted index.
    internal static int EstimateMonolithicRw(double mm)
    {
        double lower = Published[(4, 0)].Rw, upper = Published[(12, 0)].Rw;
        return (int)Math.Round(lower + (upper - lower) * Math.Log(mm / 4) / Math.Log(12d / 4));
    }

    private static IReadOnlyDictionary<int, double> MonolithicCalibration(double mm)
    {
        if (mm < 6.35 || mm > 10) return ReadOnlyDictionary<int, double>.Empty;
        // Published 8 mm monolithic specimen, Pilkington USA100B, 100–4000 Hz thirds.
        // For the same plate material both mass-law mf and coincidence f/fc scale with f*t.
        ReadOnlySpan<double> measured = [30,28,29,29,28,30,31,33,34,35,34,32,31,32,36,39,41];
        var bands = SoundInsulationConstants.ThirdOctaveBands;
        int first = bands.IndexOf(100);
        double offset = 10 * Math.Log10(mm / 8);
        var curve = new Dictionary<int, double>();
        for (int i = 0; i < measured.Length; i++)
        {
            double index = i + offset;
            if (index < 0 || index > measured.Length - 1) continue;
            int low = (int)Math.Floor(index), high = (int)Math.Ceiling(index);
            curve.Add(bands[first + i], measured[low] + (index - low) * (measured[high] - measured[low]));
        }
        return new ReadOnlyDictionary<int, double>(curve);
    }

    internal (bool Mismatch, string Status) Assess(IReadOnlyDictionary<int, double> model, RwRatingResult? rating)
    {
        var details = new List<string>();
        // A 3 dB discrepancy corresponds to a factor of about two in transmitted power.
        // This is an application screening threshold; ISO D.1's separate laboratory criterion is used below.
        if (rating is { IsValid: true } && Math.Abs(rating.Rw - Rw) >= 3)
            details.Add($"Rw model {rating.Rw}, referans {Rw} dB");
        void Compare(string label, IReadOnlyDictionary<int, double> measured, IReadOnlyDictionary<int, double> predicted)
        {
            var common = measured.Keys.Where(predicted.ContainsKey).ToArray();
            if (common.Length == 0) return;
            int f = common.MaxBy(f => Math.Abs(predicted[f] - measured[f]));
            if (Math.Abs(predicted[f] - measured[f]) >= 3)
                details.Add($"{label} {f} Hz: model {predicted[f]:F1}, referans {measured[f]:F1} dB");
        }
        Compare("Ürün oktavı", OctaveBands, GetModelOctaveBands(model));
        Compare("Kalibreli tek cam 1/3 oktavı", CalibratedThirdOctaveBands, model);
        if (ThirdOctaveRanges.Count > 0 && ThirdOctaveRanges.Keys.All(model.ContainsKey))
        {
            double total = 0, maximum = 0;
            int worst = 0;
            foreach (var (frequency, range) in ThirdOctaveRanges)
            {
                double value = Math.Round(model[frequency], 1, MidpointRounding.AwayFromZero);
                double delta = Math.Max(0, Math.Max(range.Minimum - value, value - range.Maximum));
                total += delta;
                if (delta > maximum) { maximum = delta; worst = frequency; }
            }
            if (total > 6.0 + 1e-8)
            {
                var range = ThirdOctaveRanges[worst];
                details.Add($"ISO referans numunesi {worst} Hz: model {model[worst]:F1}, aralık {range.Minimum:F1}–{range.Maximum:F1} dB. 16 bantta aralık dışı sapma toplamı {total:F1} dB (deney ölçütü 6,0 dB)");
            }
        }
        return details.Count > 0
            ? (true, $"Cam modeli referanstan ayrışıyor. {string.Join(". ", details)}. Eğri ve model derecesi yalnız yöntem karşılaştırması içindir. Tasarım için doğrulanmış ürün verisini kullanın.")
            : (false, "Cam modeli referansla karşılaştırıldı. Ürünün kurulu performansı için numuneye özgü ölçüm gerekir.");
    }

    /// <summary>Combine model thirds on a flat incident power spectral density to compare with published octave R.</summary>
    public static IReadOnlyDictionary<int, double> GetModelOctaveBands(IReadOnlyDictionary<int, double> thirds)
    {
        var result = new Dictionary<int, double>();
        foreach (int center in Octaves)
        {
            int mid = SoundInsulationConstants.ThirdOctaveBands.IndexOf(center);
            double power = 0, bandwidth = 0;
            for (int i = mid - 1; i <= mid + 1; i++)
            {
                int band = SoundInsulationConstants.ThirdOctaveBands[i];
                if (!thirds.TryGetValue(band, out double loss) || !double.IsFinite(loss)) { power = double.NaN; break; }
                var (lower, upper) = SoundInsulationConstants.ThirdOctaveEdges(band);
                bandwidth += upper - lower;
                power += (upper - lower) * Math.Pow(10, -loss / 10);
            }
            if (power > 0) result[center] = -10 * Math.Log10(power / bandwidth);
        }
        return result;
    }
}
