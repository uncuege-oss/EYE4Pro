namespace Kst.Acoustics.Core.NoiseBarrier;

public partial class NoiseBarrierEngine
{
    private const double DefaultSegmentLength = 2;
    private const double MaximumLineLength = 20_000;
    private sealed record SourceEmission(NoiseSource Source, double[] OctavePower, double Dx, double Dy, double Length);
    private sealed record PreparedEmissions(IReadOnlyList<SourceEmission> Sources, IReadOnlyList<string> Warnings);
    private sealed record PreparedSource(double[] OctavePower, Segment[] Segments);
    private readonly record struct Segment(double X, double Y, double Z, double HalfLength,
        double DirectionX, double DirectionY, double PowerOffset);

    private PreparedEmissions PrepareSourceEmissions(CancellationToken cancellationToken)
    {
        var result = new List<SourceEmission>();
        var warnings = new List<string>();
        double nearestBarrierY = _project.Barriers.Where(barrier => barrier.IsEnabled && double.IsFinite(barrier.DistanceFromBuilding))
            .Select(barrier => NoiseBarrierGeometry.BarrierY(_project, barrier)).DefaultIfEmpty(double.PositiveInfinity).Max();
        foreach (var source in _project.Sources.Where(source => source.IsEnabled))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var spectrum = PrepareSourceEmission(source, warnings, out double dx, out double dy, out double length);
            if (spectrum is null) continue;

            // Çizginin iki ucunu birlikte kullan: ara bariyerler ve eğik yollar yanlış sınıflanmasın.
            double lastY = source.IsLineLike ? source.YEnd : source.Y;
            if (Math.Min(source.Y, lastY) >= nearestBarrierY)
                warnings.Add($"'{source.Name}' tüm bariyerlerin cephe tarafında. Bu kaynağın kalkanlanması beklenmez.");
            result.Add(new SourceEmission(source, spectrum, dx, dy, length));
        }
        return new PreparedEmissions(result, warnings);
    }

    private static int SegmentCount(SourceEmission emission, double maximumSegmentLength) =>
        emission.Source.IsLineLike ? (int)Math.Ceiling(emission.Length / maximumSegmentLength) : 1;

    private static List<PreparedSource> SegmentSources(IReadOnlyList<SourceEmission> emissions,
        double maximumSegmentLength, CancellationToken cancellationToken)
    {
        var result = new List<PreparedSource>(emissions.Count);
        foreach (var emission in emissions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = emission.Source;
            if (!source.IsLineLike)
            {
                result.Add(new PreparedSource(emission.OctavePower, [new Segment(source.X, source.Y, source.Z, 0, 0, 0, 0)]));
                continue;
            }

            int count = SegmentCount(emission, maximumSegmentLength);
            double lengthPerSegment = emission.Length / count;
            double directionX = emission.Dx / emission.Length;
            double directionY = emission.Dy / emission.Length;
            double powerOffset = source.Type == SourceType.Traffic
                ? 10 * Math.Log10(lengthPerSegment)
                : -10 * Math.Log10(count);
            var segments = new Segment[count];
            for (int i = 0; i < count; i++)
            {
                if ((i & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
                double t = (i + 0.5) / count;
                segments[i] = new Segment(source.X + t * emission.Dx, source.Y + t * emission.Dy, source.Z,
                    lengthPerSegment / 2, directionX, directionY, powerOffset);
            }
            result.Add(new PreparedSource(emission.OctavePower, segments));
        }
        return result;
    }

    /// <summary>Effective octave sound power in dB for point and line sources, or dB per metre for traffic.</summary>
    public static IReadOnlyDictionary<double, double> GetSourceEmissionBands(NoiseSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new Dictionary<double, double>();
        if (!source.IsEnabled || PrepareSourceEmission(source, [], out _, out _, out _) is not { } bands)
            return result;
        for (int i = 0; i < bands.Length; i++)
            if (double.IsFinite(bands[i])) result.Add(OctaveBands[i], bands[i]);
        return result;
    }

    private static double[]? PrepareSourceEmission(NoiseSource source, List<string> warnings,
        out double dx, out double dy, out double length)
    {
        dx = dy = length = 0;
        if (!Enum.IsDefined(source.Type) || !Finite(source.X, source.Y, source.Z) ||
            source.IsLineLike && !Finite(source.XEnd, source.YEnd))
        {
            warnings.Add($"'{source.Name}' için kaynak türü veya koordinatlar geçersiz. Kaynak dışarıda bırakıldı.");
            return null;
        }
        dx = source.IsLineLike ? source.XEnd - source.X : 0;
        dy = source.IsLineLike ? source.YEnd - source.Y : 0;
        length = Math.Sqrt(dx * dx + dy * dy);
        if (source.IsLineLike && (length < MinimumDistance || !double.IsFinite(length) ||
            length > MaximumLineLength))
        {
            warnings.Add($"'{source.Name}' çizgisel kaynak uzunluğu hesap aralığı dışında. Kaynak dışarıda bırakıldı.");
            return null;
        }

        double[]? spectrum;
        if (source.Type == SourceType.Traffic)
        {
            if (!Enum.IsDefined(source.TrafficModel) || !(source.TrafficFlowVehiclesPerHour is >= 0 and <= 20_000) ||
                !(source.AverageSpeedKmh is >= 10 and <= 160) || !(source.HeavyVehiclePercent is >= 0 and <= 100))
            {
                warnings.Add($"'{source.Name}' için trafik profili, taşıt oranı, 0–20.000 taşıt/sa debi veya 10–160 km/sa hız aralığı geçersiz.");
                return null;
            }
            if (source.TrafficFlowVehiclesPerHour == 0)
            {
                warnings.Add($"'{source.Name}' sıfır debili olduğu için ses katkısı üretmiyor.");
                return null;
            }
            spectrum = GenerateTrafficSpectrum(source);
            const string trafficNote = "Trafik profilleri bantlı mühendislik önizlemesidir. Resmî taşıt emisyon modeli için doğrulanmış oktav verisi kullanın.";
            if (!warnings.Contains(trafficNote)) warnings.Add(trafficNote);
        }
        else
        {
            spectrum = NormalizeSpectrum(source, warnings);
        }
        return spectrum;
    }

    private static double[]? NormalizeSpectrum(NoiseSource source, List<string> warnings)
    {
        if (!(source.OverallLw is >= -300 and <= 200) || source.Lw is null)
        {
            warnings.Add($"'{source.Name}' için toplam Lw veya spektrum geçersiz. Kaynak dışarıda bırakıldı.");
            return null;
        }
        if (source.Lw.Any(pair => !double.IsFinite(pair.Key) || !double.IsFinite(pair.Value) || pair.Value is < -300 or > 300))
        {
            warnings.Add($"'{source.Name}' için sonlu veya geçerli olmayan spektrum değeri var. Kaynak dışarıda bırakıldı.");
            return null;
        }
        if (source.Lw.Keys.Any(f => !OctaveBands.Contains(f)))
            warnings.Add($"'{source.Name}' spektrumundaki desteklenmeyen frekanslar dışarıda bırakıldı.");

        var bands = OctaveBands.Select(f => source.Lw.GetValueOrDefault(f, double.NegativeInfinity)).ToArray();
        var power = new DecibelSum();
        foreach (double band in bands) power.Add(band);
        if (!power.HasValue)
        {
            if (source.Lw.Count > 0)
            {
                warnings.Add($"'{source.Name}' için desteklenen bant bulunmuyor. Kaynak dışarıda bırakıldı.");
                return null;
            }
            warnings.Add($"'{source.Name}' spektrumu boş. Toplam Lw sekiz banda eş enerjiyle dağıtıldı.");
            Array.Fill(bands, source.OverallLw - 10 * Math.Log10(bands.Length));
            return bands;
        }
        if (bands.Any(double.IsNegativeInfinity))
            warnings.Add($"'{source.Name}' için Lw yalnız verilen oktav bantlarına dağıtıldı. Eksik bantlara güç atanmadı.");

        for (int i = 0; i < bands.Length; i++)
            if (double.IsFinite(bands[i])) bands[i] += source.OverallLw - power.Value;
        return bands;
    }

    private static double IntegrateDistance(Segment s, ReceiverPoint r, out double spreading)
    {
        double dx = r.X - s.X;
        double dy = r.Y - s.Y;
        double dz = r.Z - s.Z;
        double distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        spreading = 20 * Math.Log10(Math.Max(MinimumDistance, distance));
        if (s.HalfLength == 0) return distance;

        double along = dx * s.DirectionX + dy * s.DirectionY;
        double across = dx * s.DirectionY - dy * s.DirectionX;
        double perpendicular = Math.Sqrt(across * across + dz * dz);
        double start = -s.HalfLength - along;
        double end = s.HalfLength - along;
        double closestAlong = Math.Max(0, Math.Max(start, -end));
        if (perpendicular * perpendicular + closestAlong * closestAlong < MinimumDistance * MinimumDistance)
            return 0;

        // Doğrusal hücrede 1/r²'nin ortalamasını kapalı biçimde al.
        // Orijinden uzak neredeyse eşdoğrusal hücrede analitik limit kullanılır.
        double mean = perpendicular < 1e-9
            ? 1 / (start * end)
            : Math.Atan2(perpendicular * (2 * s.HalfLength), perpendicular * perpendicular + start * end)
              / (perpendicular * (2 * s.HalfLength));
        if (mean > 0 && double.IsFinite(mean))
            spreading = -10 * Math.Log10(mean);
        return distance;
    }

    private static double AtmosphericAbsorption(double frequency, double temperature, double humidity)
    {
        // ISO 9613-1, standart atmosfer basıncında bant merkezi katsayısı (dB/m).
        double t = temperature + 273.15;
        const double reference = 293.15;
        double saturation = Math.Pow(10, -6.8346 * Math.Pow(273.16 / t, 1.261) + 4.6151);
        double h = humidity * saturation;
        double oxygen = 24 + 40400 * h * (0.02 + h) / (0.391 + h);
        double nitrogen = Math.Sqrt(reference / t) *
            (9 + 280 * h * Math.Exp(-4.17 * (Math.Pow(reference / t, 1.0 / 3) - 1)));
        double f2 = frequency * frequency;
        return 8.686 * f2 * (1.84e-11 * Math.Sqrt(t / reference) + Math.Pow(t / reference, -2.5) *
            (0.01275 * Math.Exp(-2239.1 / t) / (oxygen + f2 / oxygen) +
             0.1068 * Math.Exp(-3352 / t) / (nitrogen + f2 / nitrogen)));
    }

    private sealed record TrafficProfile(double BaseLevel, double ReferenceSpeed, double SpeedSlope,
        double HeavyWeight, double[] Shape);

    private static readonly Dictionary<TrafficEmissionModel, TrafficProfile> TrafficProfiles = new()
    {
        [TrafficEmissionModel.EngineeringPreview] = new(58, 70, 30, 4, [-18, -12, -7, -4, -3, -6, -12, -22]),
        [TrafficEmissionModel.CnossosEuPreview] = new(59.5, 70, 27, 5.5, [-15, -10, -6, -3.5, -3, -6.5, -13, -24]),
        [TrafficEmissionModel.FhwaTnmPreview] = new(60.5, 88, 34, 7, [-12, -8, -5, -4, -4.5, -7.5, -14, -25]),
        [TrafficEmissionModel.NmpbRoutesPreview] = new(58.7, 70, 30, 6, [-14, -9, -5.5, -3, -3.5, -7, -14.5, -26])
    };

    private static double[] GenerateTrafficSpectrum(NoiseSource source)
    {
        var profile = TrafficProfiles[source.TrafficModel];
        double speedRatio = Math.Log10(source.AverageSpeedKmh / profile.ReferenceSpeed);
        double heavy = source.HeavyVehiclePercent / 100;
        var lightBands = new double[OctaveBands.Count];
        var heavyBands = new double[OctaveBands.Count];
        double lightSum = 0, heavySum = 0;
        for (int i = 0; i < OctaveBands.Count; i++)
        {
            // Önizleme modeli: ağır taşıt bileşeni alt bantlara, daha hızlı akış lastik bantlarına ağırlık verir.
            double octave = Math.Log2(OctaveBands[i] / 1000);
            double rollingTilt = 2.5 * octave * speedRatio;
            lightBands[i] = Math.Pow(10, (profile.Shape[i] + rollingTilt) / 10);
            heavyBands[i] = Math.Pow(10, (profile.Shape[i] + 0.65 * rollingTilt - 1.2 * octave) / 10);
            lightSum += lightBands[i];
            heavySum += heavyBands[i];
        }
        double baseLevel = profile.BaseLevel + 10 * Math.Log10(source.TrafficFlowVehiclesPerHour / 100) +
            profile.SpeedSlope * speedRatio + 23.5;

        // Referans geniş bant ölçeği korunur; hafif/ağır sınıflar enerji olarak birleşir.
        var levels = new double[OctaveBands.Count];
        for (int i = 0; i < levels.Length; i++)
            levels[i] = baseLevel + 10 * Math.Log10((1 - heavy) * lightBands[i] / lightSum +
                heavy * (1 + profile.HeavyWeight) * heavyBands[i] / heavySum);
        return levels;
    }
}
