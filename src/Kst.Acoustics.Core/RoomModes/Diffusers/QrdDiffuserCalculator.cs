namespace Kst.Acoustics.Core.RoomModes.Diffusers;

public static class QrdDiffuserCalculator
{
    public static IReadOnlyList<int> SupportedPrimeOrders { get; } = Array.AsReadOnly<int>([7, 11, 13, 17]);

    public static DiffuserDesignResult Calculate(DiffuserDesignInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var result = new DiffuserDesignResult();
        if (!DiffuserSuitabilityAnalyzer.Prepare(input, result, DiffuserType.Qrd1D)) return result;
        result.DividerThicknessMm = input.DividerThicknessMm;

        double depthStep = (input.SoundSpeed * 1000 / input.TargetFrequencyHz) / (2 * input.PrimeOrder);
        for (int n = 0; n < input.PrimeOrder; n++)
        {
            int residue = n * n % input.PrimeOrder;
            double depth = DiffuserSuitabilityAnalyzer.ManufactureDepth(residue * depthStep, input.MaxDepthLimitMm, result);
            result.Wells.Add(new DiffuserWell(n + 1, residue, input.WellWidthMm, depth));
        }

        DiffuserSuitabilityAnalyzer.Evaluate(input, result);
        return result;
    }

    public static bool IsSupportedPrime(int value) => SupportedPrimeOrders.Contains(value);
}
