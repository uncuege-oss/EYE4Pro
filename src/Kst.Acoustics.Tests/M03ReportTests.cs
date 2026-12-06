using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M03ReportTests
{
    [Fact]
    public void TextReportIncludesInputsWarningsAndCompositeRatingFromSameCalculation()
    {
        var concrete = SoundInsulationLibrary.GetBuiltInMaterials().Single(material => material.Id == "CONC_NORMAL");
        var wall = new WallAssembly("wall", "Beton duvar", [new(concrete, .2)], StudSpacing: .6, ConnectionType: "Direct");
        var design = SoundInsulationCalculator.Calculate(wall);
        var measured = SoundInsulationConstants.ThirdOctaveBands.ToDictionary(f => f, _ => 26d);
        var opening = new WallAssembly("door", "Ölçülen kapı", []);
        var composite = SoundInsulationCalculator.CalculateComposite([
            new(wall, 10),
            new CompositeElement(opening, 2) { MeasuredSpectrum = measured }
        ]);

        var report = SoundInsulationReportService.GenerateTextReport(design, composite);

        Assert.Contains("Beton duvar", report);
        Assert.Contains("Yöntem: Ampirik", report);
        Assert.Contains("Doğrudan", report);
        Assert.Contains("dikme aralığı", report);
        Assert.Contains("kg/m³", report);
        Assert.Contains("Ölçülen kapı", report);
        Assert.Contains("Ölçülmüş bant eğrisi", report);
        Assert.Contains($"Rw (C; Ctr) = {composite.RwRating.Rw} ({composite.RwRating.C}; {composite.RwRating.Ctr})", report);
        Assert.Contains("İletilen enerji payı", report);
    }

    [Fact]
    public void InvalidCompositeShowsMissingRating()
    {
        var valid = SoundInsulationCalculator.Calculate(SoundInsulationLibrary.GetSampleAssemblies()[0]);
        var invalid = SoundInsulationCalculator.CalculateComposite([new(valid.Assembly, -1)]);
        var report = SoundInsulationReportService.GenerateTextReport(valid, invalid);
        Assert.Contains("Rw hesaplanamadı.", report);
        Assert.Contains("alan sonlu ve pozitif olmalıdır", report);
    }
}
