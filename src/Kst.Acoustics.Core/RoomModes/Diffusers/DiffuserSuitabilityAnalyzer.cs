namespace Kst.Acoustics.Core.RoomModes.Diffusers;

public static class DiffuserSuitabilityAnalyzer
{
    internal static bool Prepare(DiffuserDesignInput input, DiffuserPanelResult result, DiffuserType type)
    {
        result.Type = type;
        result.TargetFrequencyHz = input.TargetFrequencyHz;
        result.PrimeOrder = input.PrimeOrder;
        result.HasRoomContext = input.SchroederFrequencyHz.HasValue;

        string? error = null;
        if (input.Type != type && !(type == DiffuserType.Skyline2D && input.Type == DiffuserType.Qrd1D))
            error = "Panel tipi bu hesaplayıcıyla uyumsuz.";
        else if (!QrdDiffuserCalculator.IsSupportedPrime(input.PrimeOrder))
            error = "Desteklenen asal sıralar 7, 11, 13 ve 17'dir.";
        else if (!Positive(input.TargetFrequencyHz) || !Positive(input.WellWidthMm) ||
                 !Positive(input.SoundSpeed) || !Positive(input.MaxDepthLimitMm))
            error = "Hedef frekans, ses hızı, hücre genişliği ve derinlik sınırı pozitif ve sonlu olmalıdır.";
        else if (type == DiffuserType.Qrd1D &&
            (!Positive(input.PanelHeightMm) || !double.IsFinite(input.DividerThicknessMm) || input.DividerThicknessMm < 0))
            error = "QRD panel yüksekliği pozitif, bölücü kalınlığı sıfır veya pozitif olmalıdır.";
        else if (input.SchroederFrequencyHz is double fs && !Positive(fs))
            error = "Odanın Schroeder geçiş frekansı pozitif ve sonlu olmalıdır.";
        else if ((input.LowerFrequencyHz is double low && !Positive(low)) ||
                 (input.UpperFrequencyHz is double high && !Positive(high)) ||
                 input.LowerFrequencyHz >= input.UpperFrequencyHz)
            error = "İstenen bant uçları pozitif ve sonlu olmalı ve alt frekans üst frekanstan küçük olmalıdır.";
        if (error is null)
        {
            double pitch = input.WellWidthMm + (type == DiffuserType.Qrd1D ? input.DividerThicknessMm : 0);
            double period = input.PrimeOrder * pitch;
            double speedMm = input.SoundSpeed * 1000;
            double wavelength = speedMm / input.TargetFrequencyHz;
            double widthLimit = (speedMm / input.WellWidthMm) / 2;
            double periodLimit = speedMm / period;
            if (Positive(period) && Positive(wavelength / (2 * input.PrimeOrder)) && Positive(widthLimit) && Positive(periodLimit))
            {
                result.PanelWidthMm = period;
                result.PanelHeightMm = type == DiffuserType.Qrd1D ? input.PanelHeightMm : period;
                result.PeriodThresholdHz = periodLimit;
                result.UpperPlaneWaveLimitHz = widthLimit;
                return true;
            }
            error = "Girdilerle sonlu ve pozitif bir panel geometrisi hesaplanamadı.";
        }

        result.Recommendation = "Tasarım girdilerini düzeltin.";
        result.Warnings.Add(error);
        return false;
    }

    private static bool Positive(double number) => double.IsFinite(number) && number > 0;

    internal static double ManufactureDepth(double idealDepth, double limit, DiffuserPanelResult result)
    {
        result.RequiredMaxDepthMm = Math.Max(result.RequiredMaxDepthMm, idealDepth);
        // Allow a few ULPs for the equality case at the theoretical depth limit.
        if (idealDepth > limit && idealDepth - limit > 4 * (Math.BitIncrement(limit) - limit))
            result.ClippedElementCount++;

        double depth = Math.Round(Math.Min(idealDepth, limit), 1);
        if (depth > limit) depth = Math.Floor(limit * 10) / 10;
        result.MaxDepthMm = Math.Max(result.MaxDepthMm, depth);
        return depth;
    }

    public static void Analyze(DiffuserDesignInput input, DiffuserDesignResult result) =>
        Evaluate(input, result);

    internal static void Evaluate(DiffuserDesignInput input, DiffuserPanelResult result)
    {
        if (!result.HasGeometry) return;
        result.Suitability = DiffuserSuitability.Suitable;
        double target = input.TargetFrequencyHz;
        if (result.HasRoomContext && target < 100)
        {
            result.Suitability = DiffuserSuitability.NotRecommended;
            result.Warnings.Add("Çok düşük hedef frekans için önce bas tuzağı veya ayarlı yutucu değerlendirilmelidir.");
        }
        else if (result.HasRoomContext && target < 160)
        {
            result.Suitability = DiffuserSuitability.Conditional;
            result.Warnings.Add("Düşük hedef frekansı için kullanılabilir panel derinliğini ve yerleşim mesafesini kontrol edin.");
        }

        if (input.SchroederFrequencyHz is double fs && target < 0.75 * fs)
        {
            if (result.Suitability == DiffuserSuitability.Suitable) result.Suitability = DiffuserSuitability.Conditional;
            result.Warnings.Add("Hedef frekans odanın Schroeder geçişinin belirgin altında. Modal sorun için önce düşük frekans yutucularını değerlendirin.");
        }

        if (result.IsClipped)
            result.Warnings.Add($"{result.ClippedElementCount} elemanın derinliği kırpıldı. Hedef dizi için gereken azami derinlik {result.RequiredMaxDepthMm:0.##} mm.");
        bool distinctDepths = result switch
        {
            DiffuserDesignResult qrd => DistinctDepths(qrd.Wells.Select(well => (well.Residue, well.DepthMm))),
            SkylineDiffuserResult skyline => DistinctDepths(skyline.Cells.Select(cell => (cell.Residue, cell.DepthMm))),
            _ => false
        };
        if (!result.IsClipped && !distinctDepths)
            result.Warnings.Add("0,1 mm üretim adımında farklı dizi değerleri aynı fiziksel derinliğe yuvarlanıyor.");

        double lower = Math.Max(Math.Max(target, result.PeriodThresholdHz), input.LowerFrequencyHz ?? 0);
        double upper = Math.Min(result.UpperPlaneWaveLimitHz, input.UpperFrequencyHz ?? double.PositiveInfinity);
        if (target < result.PeriodThresholdHz)
        {
            if (result.Suitability == DiffuserSuitability.Suitable) result.Suitability = DiffuserSuitability.Conditional;
            result.Warnings.Add($"Hedefte periyot kısadır. Dik gelişte ilk yan kırınım mertebesi {result.PeriodThresholdHz:0.#} Hz civarında açılır.");
        }
        if (target >= result.UpperPlaneWaveLimitHz)
            result.Warnings.Add("Hedef frekans hücre genişliğinin üst sınırına ulaşıyor veya bu sınırı aşıyor.");
        if (lower >= upper)
            result.Warnings.Add("İstenen hedef, periyot ve hücre genişliğiyle kullanılabilir tahmini aralık bulunamadı.");

        if (result.IsClipped || !distinctDepths || lower >= upper)
        {
            result.Suitability = DiffuserSuitability.NotRecommended;
            result.Recommendation = "Hedefi veya panel ölçülerini değiştirip diziyi yeniden değerlendirin.";
            return;
        }

        result.LowerFrequencyHz = lower;
        result.UpperFrequencyHz = upper;
        result.HasEstimatedBand = true;
        double rephase = target * input.PrimeOrder;
        if (rephase >= lower && rephase <= upper)
            result.Warnings.Add($"İdeal dizide {rephase:0.#} Hz ve tam katlarında kuyu fazları yeniden hizalanır. Bu frekanslarda saçılma azalabilir.");

        result.Recommendation = result.Suitability switch
        {
            DiffuserSuitability.Suitable => "Hedef dizi panel ölçülerine sığıyor. Tahmini aralık ideal periyodik geometrinin dik geliş hesabıdır.",
            DiffuserSuitability.Conditional => "Geometri oluşturuldu. Hedef frekanstaki sınırlamaları ve kullanılabilir yerleşim alanını kontrol edin.",
            _ => "Bu düşük frekans hedefinde modal kontrol için öncelikle bas tuzağı veya ayarlı yutucu değerlendirin."
        };
    }

    private static bool DistinctDepths(IEnumerable<(int Residue, double Depth)> values)
    {
        var levels = new Dictionary<double, int>();
        foreach (var (residue, depth) in values)
        {
            if (levels.TryGetValue(depth, out int previous) && previous != residue) return false;
            levels[depth] = residue;
        }
        return levels.Count > 1;
    }
}
