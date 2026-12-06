namespace Kst.Acoustics.Core.RoomModes.Diffusers;

public static class SkylineDiffuserCalculator
{
    public static SkylineDiffuserResult Calculate(DiffuserDesignInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var result = new SkylineDiffuserResult();
        if (!DiffuserSuitabilityAnalyzer.Prepare(input, result, DiffuserType.Skyline2D)) return result;
        result.CellSizeMm = input.WellWidthMm;

        double depthStep = (input.SoundSpeed * 1000 / input.TargetFrequencyHz) / (2 * input.PrimeOrder);
        for (int row = 0; row < input.PrimeOrder; row++)
        {
            for (int column = 0; column < input.PrimeOrder; column++)
            {
                int residue = (row * row + column * column) % input.PrimeOrder;
                double depth = DiffuserSuitabilityAnalyzer.ManufactureDepth(residue * depthStep, input.MaxDepthLimitMm, result);
                result.Cells.Add(new SkylineCell(row + 1, column + 1, residue, input.WellWidthMm, depth));
            }
        }

        DiffuserSuitabilityAnalyzer.Evaluate(input, result);
        return result;
    }
}
