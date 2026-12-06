using System.Globalization;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M03MeasurementAndExportTests
{
    [Theory]
    [InlineData("Frekans;Dn,e (dB)")]
    [InlineData("Hz;Enerji iletim katsayısı τ")]
    [InlineData("Frequency (kHz);R (dB)")]
    [InlineData("Hz;R (Pa)")]
    [InlineData("Hz;R' (dB)")]
    public void MeasuredImportsRejectOtherQuantitiesAndUnits(string header)
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            SoundInsulationViewModel.ReadMeasuredSpectrum([header, "500;40"]));
        Assert.Contains("Satır 1", error.Message);
        Assert.Contains(header, error.Message);
    }

    [Fact]
    public void MeasurementColumnsMapByNameAndAcceptExistingHeaderlessFiles()
    {
        var expected = SoundInsulationViewModel.ReadMeasuredSpectrum(["500;28,25"]);
        var swapped = SoundInsulationViewModel.ReadMeasuredSpectrum(["R [dB];Frequency (Hz)", "28.25;500"]);
        Assert.Equal(expected[500], swapped[500]);
        Assert.Equal(28.25, swapped[500]);
    }

    [Fact]
    public async Task PorousSampleRemainsUnratedInCompositeThroughTheEditorAndTheCore()
    {
        using var vm = new SoundInsulationViewModel();
        vm.SelectedMethod = CalculationMethod.TMM;
        var layer = Assert.Single(vm.Layers);
        layer.LayerKind = SoundInsulationLayerViewModel.Porous;
        layer.SelectedMaterial = new SoundInsulationMaterial { Id = "wool", Name = "Yün", Category = "Dolgu", Density = 40,
            FlowResistivity = 10000, Porosity = .95, Tortuosity = 1.1, ViscousLengthUm = 100, ThermalLengthUm = 200 };
        layer.ThicknessMm = 100;
        await vm.AddCompositeElementCommand.ExecuteAsync(null);

        var computed = Assert.Single(vm.CompositeElements).Result!;
        Assert.Null(computed.RwRating);
        var element = new CompositeElement(computed.Assembly, 1);
        foreach (var composite in new[] { vm.CompositeResult!, SoundInsulationCalculator.CalculateComposite([element]),
            SoundInsulationCalculator.CalculateComposite([element], [computed.TransmissionLossValues]) })
        {
            Assert.Equal(21, composite.TransmissionLossValues.Count);
            Assert.False(composite.RwRating.IsValid);
            Assert.False(composite.RwRating.IsEligible);
            Assert.Null(composite.RwRating.Stc);
            Assert.Null(composite.RwRating.Oitc);
            Assert.Contains(composite.Warnings, w => w.Contains("Masif yaprak"));
            Assert.Contains(composite.Warnings, w => w.Contains("kompozit Rw"));
        }

        var measured = SoundInsulationCalculator.CalculateComposite([element with { MeasuredSpectrum = computed.TransmissionLossValues }]);
        Assert.True(measured.RwRating.IsValid);
    }

    [Fact]
    public void ExportedRawAndQuantizedBandsReproduceAllFiveRatings()
    {
        int[] iso = [100,125,160,200,250,315,400,500,630,800,1000,1250,1600,2000,2500,3150];
        int[] shape = [-19,-16,-13,-10,-7,-4,-1,0,1,2,3,4,4,4,4,4];
        var levels = SoundInsulationConstants.ThirdOctaveBands.ToDictionary(f => f, _ => 50d);
        for (int i = 0; i < iso.Length; i++)
            levels[iso[i]] = 50 + shape[i] - (i < 4 ? 2.75 : i < 7 ? 1 : 2);
        var wall = new WallAssembly("m","Ölçülen bileşen",[]);
        var rating = RwRatingCalculator.Calculate(levels);
        Assert.Equal(50, rating.Rw);
        var result = new SoundInsulationResult(wall, levels, [], RwRating: rating) { CappedBands = [100] };
        var composite = SoundInsulationCalculator.CalculateComposite([new CompositeElement(wall, 1) { MeasuredSpectrum = levels }]);
        var text = SoundInsulationReportService.GenerateTextReport(result, composite);
        Assert.Contains("100\t28.25\t28.3\t\t*", text);
        var exported = SoundInsulationReportService.GenerateBandTable(result, composite)
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        var columns = Array.IndexOf(exported[0].Split('\t'), "Frekans (Hz)");
        foreach (var curve in exported.Skip(1).Select(line => line.Split('\t')).GroupBy(cells => cells[0]))
        {
            var restored = curve.ToDictionary(c => int.Parse(c[columns]), c => double.Parse(c[columns + 1], CultureInfo.InvariantCulture));
            var calculated = RwRatingCalculator.Calculate(restored);
            Assert.Equal((rating.Rw, rating.C, rating.Ctr, rating.Stc, rating.Oitc),
                (calculated.Rw, calculated.C, calculated.Ctr, calculated.Stc, calculated.Oitc));
        }
        int[] stcBands = [125,160,200,250,315,400,500,630,800,1000,1250,1600,2000,2500,3150,4000];
        int[] stcShape = [-16,-13,-10,-7,-4,-1,0,1,2,3,4,4,4,4,4,4];
        for (int i = 0; i < stcBands.Length; i++) levels[stcBands[i]] = 50 + stcShape[i] + .46;
        result = result with { RwRating = RwRatingCalculator.Calculate(levels) };
        text = SoundInsulationReportService.GenerateTextReport(result);
        Assert.Contains("500\t50.46\t50.5\t50\t", text);
        var reportBands = text.Split(Environment.NewLine).Select(line => line.Split('\t'))
            .Where(cells => cells.Length == 5 && int.TryParse(cells[0], out _))
            .ToDictionary(cells => int.Parse(cells[0]), cells => double.Parse(cells[1], CultureInfo.InvariantCulture));
        Assert.Equal(52, RwRatingCalculator.Calculate(reportBands).Stc);
        Assert.Equal(52, result.RwRating!.Stc);
    }

    [Fact]
    public void GlassReportIdentifiesTheModelReferenceAndSampleLimitsSeparately()
    {
        var catalog = SoundInsulationLibrary.GetBuiltInMaterials();
        var glass = catalog.Single(m => m.Id == "GLASS_FLOAT");
        var air = catalog.Single(m => m.Id == "AIR");
        var wall = new WallAssembly("g", "Deneme camı", [new(glass,.006), new(air,.016,true), new(glass,.006)])
            { TemplateName = "Cam şablonu", TemplateDescription = "Başlangıç koşulları" };
        var result = SoundInsulationCalculator.Calculate(wall);
        var report = SoundInsulationReportService.GenerateTextReport(result);
        Assert.Contains("Başlangıç şablonu: Cam şablonu", report);
        Assert.Contains(result.GlazingValidity, report);
        Assert.Contains(result.GlazingReference!.SourceUrl, report);
        Assert.Contains(result.GlazingReference.RangeNote, report);
        Assert.Contains(result.GlazingReference.RangeSourceUrl, report);
        Assert.Contains("oktav · Referans", report);
        var single = SoundInsulationCalculator.Calculate(wall with { Layers = [new(glass,.008)] });
        report = SoundInsulationReportService.GenerateTextReport(single);
        Assert.Contains(single.GlazingReference!.CalibrationSourceUrl, report);
        Assert.Contains("Referans tahmini", report);
    }
}
