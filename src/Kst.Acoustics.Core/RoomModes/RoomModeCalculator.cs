namespace Kst.Acoustics.Core.RoomModes;

public static class RoomModeCalculator
{
    private const int MaximumModes = 2_000_000;

    public static RoomModeResult Calculate(RoomModeInput input) => Calculate(input, CancellationToken.None);

    public static RoomModeResult Calculate(RoomModeInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var result = new RoomModeResult();
        if (!Validate(input, result) || !SetReverberation(input, result)) return result;

        double c = CalculateSpeedOfSound(input.Temperature);
        double xStep = (c / 2) / input.LengthX, yStep = (c / 2) / input.LengthY, zStep = (c / 2) / input.LengthZ;
        double frequencyScale = input.MaxFrequency < 1e-100 ? input.MaxFrequency : 1;
        double limit = input.MaxFrequency / frequencyScale;
        xStep /= frequencyScale;
        yStep /= frequencyScale;
        zStep /= frequencyScale;
        double maxX = limit / xStep, maxY = limit / yStep, maxZ = limit / zStep;

        // Every lattice point within this inscribed box lies inside the frequency ellipsoid.
        // Very large inputs are thus rejected before conversion to integer indices or allocation.
        double root3 = Math.Sqrt(3);
        double guaranteed = (Math.Floor(maxX / root3) + 1) * (Math.Floor(maxY / root3) + 1) * (Math.Floor(maxZ / root3) + 1) - 1;
        if (!double.IsFinite(guaranteed) || guaranteed > MaximumModes || Math.Max(maxX, Math.Max(maxY, maxZ)) > MaximumModes + 1)
            return RejectWorkload();

        // Count actual in-band modes before allocating the result array. No enclosing 3D box is scanned.
        int strideZ = (int)Math.Floor(maxZ) + 2, strideY = (int)Math.Floor(maxY) + 2;
        int count = VisitRows(null, null);
        if (count > MaximumModes) return RejectWorkload();
        var frequencies = new double[count];
        var indices = new int[count];
        VisitRows(frequencies, indices);

        // Sort contiguous numerical arrays, then allocate result objects once in final display order.
        // The packed index is bounded by the rectangular box; its volume is < 27 × MaximumModes
        // since each axis of the bounding box is < 3 times the corresponding inscribed-box axis.
        cancellationToken.ThrowIfCancellationRequested();
        if (cancellationToken.CanBeCanceled)
        {
            try { frequencies.AsSpan().Sort(indices.AsSpan(), new FrequencyComparer(cancellationToken)); }
            catch (InvalidOperationException ex) when (ex.InnerException is OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw;
            }
        }
        else
            frequencies.AsSpan().Sort(indices.AsSpan());
        var modes = new List<RoomMode>(count);
        for (int i = 0; i < count;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int end = i + 1;
            while (end < count && frequencies[end] == frequencies[i]) end++;
            if (end > i + 1) indices.AsSpan(i, end - i).Sort();
            for (; i < end; i++)
            {
                int code = indices[i];
                int nz = code % strideZ, row = code / strideZ;
                int ny = row % strideY, nx = row / strideY;
                modes.Add(new RoomMode(frequencies[i], nx, ny, nz, ModeTypeUnchecked(nx, ny, nz)));
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        result.Modes = modes;
        result.SpeedOfSound = c;
        result.Geometry = RoomModalGeometry.From(input);
        result.IsValid = true;
        RoomRatioAnalyzer.Analyze(input, result);
        return result;

        RoomModeResult RejectWorkload() => new() { Warnings = ["Hesap boyutu güvenli sınırı aşıyor. Oda boyutlarını veya üst frekansı azaltın."] };

        int VisitRows(double[]? frequencies, int[]? indices)
        {
            int total = 0;
            int xLimit = (int)Math.Floor(maxX) + 1;
            int yAxisLimit = (int)Math.Floor(maxY) + 1;
            int zAxisLimit = (int)Math.Floor(maxZ) + 1;
            double limitSquared = limit * limit;
            for (int nx = 0; nx <= xLimit; nx++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double fx = nx == 0 ? 0 : nx * xStep;
                if (fx > limit) break;
                double fxSquared = fx * fx;
                double yzBudget = (limit - fx) * (limit + fx);
                int yLimit = Math.Min(yAxisLimit, (int)Math.Floor(Math.Sqrt(yzBudget) / yStep) + 1);
                for (int ny = 0; ny <= yLimit; ny++)
                {
                    if ((ny & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
                    double fy = ny == 0 ? 0 : ny * yStep;
                    double xySquared = fxSquared + fy * fy;
                    if (Math.Sqrt(xySquared) > limit) break;
                    double zBudget = Math.Max(0, limitSquared - xySquared);
                    int nzMax = (int)Math.Floor(Math.Sqrt(zBudget) / zStep);
                    // Correct final lattice membership at a machine-precision cutoff.
                    while (nzMax > 0 && Frequency(xySquared, nzMax, zStep) > limit) nzMax--;
                    while (nzMax < zAxisLimit && Frequency(xySquared, nzMax + 1, zStep) <= limit) nzMax++;
                    int nzMin = nx == 0 && ny == 0 ? 1 : 0;
                    int start = total;
                    total += nzMax - nzMin + 1;
                    if (total > MaximumModes) return total;
                    if (frequencies is null || indices is null) continue;
                    int rowCode = (nx * strideY + ny) * strideZ;
                    for (int nz = nzMin; nz <= nzMax; nz++)
                    {
                        if ((nz & 2047) == 0) cancellationToken.ThrowIfCancellationRequested();
                        frequencies[start] = frequencyScale * Frequency(xySquared, nz, zStep);
                        indices[start++] = rowCode + nz;
                    }
                }
            }
            return total;
        }
    }

    private readonly struct FrequencyComparer(CancellationToken token) : IComparer<double>
    {
        public int Compare(double x, double y)
        {
            token.ThrowIfCancellationRequested();
            return x.CompareTo(y);
        }
    }

    private static double Frequency(double xySquared, int nz, double zStep)
    {
        double fz = nz == 0 ? 0 : nz * zStep;
        return Math.Sqrt(xySquared + fz * fz);
    }

    /// <summary>Updates the decay estimate without enumerating modes when all modal inputs are unchanged.</summary>
    public static RoomModeResult UpdateReverberation(RoomModeInput input, RoomModeResult previous)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(previous);
        if (previous.Geometry != RoomModalGeometry.From(input)) return Calculate(input);
        var result = new RoomModeResult();
        if (!SetReverberation(input, result)) return result;
        result.IsValid = true;
        result.Geometry = previous.Geometry;
        result.Modes = previous.Modes;
        result.SpeedOfSound = previous.SpeedOfSound;
        result.RatioAnalysis = previous.RatioAnalysis;
        result.IsInBoltRegion = previous.IsInBoltRegion;
        return result;
    }

    private static bool Validate(RoomModeInput input, RoomModeResult result)
    {
        if (!double.IsFinite(input.LengthX) || !double.IsFinite(input.LengthY) || !double.IsFinite(input.LengthZ) ||
            input.LengthX <= 0 || input.LengthY <= 0 || input.LengthZ <= 0 || !double.IsFinite(input.Volume) || input.Volume <= 0)
            result.Warnings.Add("Oda boyutları ve hacmi pozitif ve sonlu olmalıdır.");
        if (input.Temperature <= -273.15 || !double.IsFinite(input.Temperature))
            result.Warnings.Add("Sıcaklık mutlak sıfırın üzerinde ve sonlu olmalıdır.");
        if (!(input.MaxFrequency > 0 && input.MaxFrequency <= 2000))
            result.Warnings.Add("Maksimum frekans 0–2000 Hz aralığında ve sıfırdan büyük olmalıdır.");
        return result.Warnings.Count == 0;
    }

    public static double CalculateSpeedOfSound(double temperatureCelsius) =>
        331.3 * Math.Sqrt(1 + temperatureCelsius / 273.15);

    private static bool SetReverberation(RoomModeInput input, RoomModeResult result)
    {
        if (input.RT60 is double supplied && (!double.IsFinite(supplied) || supplied < 0))
        {
            result.Warnings.Add("RT60 sonlu ve negatif olmayan bir değer olmalıdır.");
            return false;
        }
        bool estimated = !(input.RT60 > 0);
        double rt = estimated ? EstimateDefaultRT60(input.Volume) : input.RT60!.Value;
        double fs = 2000 * (Math.Sqrt(rt) / Math.Sqrt(input.Volume));
        if (!double.IsFinite(fs) || fs <= 0)
        {
            result.Warnings.Add("Oda hacmi ve RT60 ile sonlu bir Schroeder geçiş frekansı hesaplanamadı.");
            return false;
        }
        result.IsRT60Estimated = estimated;
        result.EffectiveRT60 = rt;
        result.SchroederFrequency = fs;
        if (estimated)
            result.Warnings.Add($"RT60 hacimden tahmin edildi. RT60 ±%20 değişirse Schroeder frekansı {fs * Math.Sqrt(0.8):G4}–{fs * Math.Sqrt(1.2):G4} Hz olur. Tasarım kararında ölçülen RT60 değerini kullanın.");
        return true;
    }

    // Engineering presets are joined continuously between representative volumes. They describe a
    // fallback scenario only. Room finishes and a measured decay time take precedence in design.
    private static double EstimateDefaultRT60(double volume) => volume switch
    {
        <= 20 => 0.35,
        <= 80 => 0.35 + (volume - 20) * (0.45 - 0.35) / 60,
        <= 210 => 0.45 + (volume - 80) * (0.60 - 0.45) / 130,
        <= 390 => 0.60 + (volume - 210) * (0.80 - 0.60) / 180,
        _ => 0.80
    };

    public static bool AreCoincident(double a, double b) =>
        double.IsFinite(a) && double.IsFinite(b) && Math.Abs(a - b) <= 1e-12 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

    public static RoomModeType DetermineModeType(int nx, int ny, int nz)
    {
        if (nx < 0 || ny < 0 || nz < 0 || (nx == 0 && ny == 0 && nz == 0))
            throw new ArgumentOutOfRangeException(nameof(nx), "Mod indisleri negatif olamaz ve en az bir indis pozitif olmalıdır.");
        return ModeTypeUnchecked(nx, ny, nz);
    }

    private static RoomModeType ModeTypeUnchecked(int nx, int ny, int nz) =>
        ((nx > 0 ? 1 : 0) + (ny > 0 ? 1 : 0) + (nz > 0 ? 1 : 0)) switch
        {
            1 => RoomModeType.Axial,
            2 => RoomModeType.Tangential,
            _ => RoomModeType.Oblique
        };
}

internal readonly record struct RoomModalGeometry(double X, double Y, double Z, double Temperature, double MaximumFrequency)
{
    public static RoomModalGeometry From(RoomModeInput input) =>
        new(input.LengthX, input.LengthY, input.LengthZ, input.Temperature, input.MaxFrequency);
}
