using System.Text.Json;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M03ProjectEditingTests
{
    [Fact]
    public async Task ContradictoryLayerInAnAlternativeIsRejectedBeforeReplacingCurrentWork()
    {
        using var model = new SoundInsulationViewModel();
        var current = model.CaptureProject();
        var wall = current.Wall with { Name = "Deneme B", Layers =
            [current.Wall.Layers[0] with { IsAirGap = false, HasPorousFill = true }] };
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(current with { Alternatives = [new(wall, "B", true)] }));
            Assert.False(await model.OpenProjectPathAsync(path));
            Assert.Contains("Deneme B", model.StatusMessage);
            Assert.Contains("Katman 1", model.StatusMessage);
            Assert.Equal(current.Wall.Id, model.CaptureAssembly().Id);
            Assert.False(model.IsDirty);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task AreaUndoRestoresTheSameCachedSpectrumAndCompositeBands()
    {
        using var model = new SoundInsulationViewModel();
        await model.AddCompositeElementCommand.ExecuteAsync(null);
        var row = Assert.Single(model.CompositeElements);
        var spectrum = row.Result;
        var previous = model.CompositeResult!.TransmissionLossValues.ToArray();
        row.AreaM2 = 3.25;
        var edited = model.CompositeResult!.TransmissionLossValues.ToArray();
        model.UndoCommand.Execute(null);
        Assert.Equal(10, row.AreaM2);
        Assert.Same(row, Assert.Single(model.CompositeElements));
        Assert.Same(spectrum, row.Result);
        Assert.Equal(previous, model.CompositeResult!.TransmissionLossValues.ToArray());
        model.RedoCommand.Execute(null);
        Assert.Equal(3.25, row.AreaM2);
        Assert.Equal(edited, model.CompositeResult!.TransmissionLossValues.ToArray());
    }

    [Fact]
    public void TemplateProvenanceSurvivesChangesToCurrentDesignAndUserDescription()
    {
        using var model = new SoundInsulationViewModel();
        var glass = model.TemplateOptions.Single(template => template.Wall.Id == "TMM_01");
        model.ApplyTemplateCommand.Execute(glass);
        model.Layers[1].LayerKind = SoundInsulationLayerViewModel.Porous;
        model.Layers[1].ThicknessMm = 75;
        model.Description = "Yün dolgulu tasarım";
        var snapshot = model.CaptureAssembly();
        Assert.Equal(glass.Name, snapshot.TemplateName);
        Assert.Equal(glass.Wall.Description, snapshot.TemplateDescription);
        Assert.Equal(model.Description, snapshot.Description);
        Assert.True(snapshot.Layers[1].HasPorousFill);
        Assert.Equal(0.075, snapshot.Layers[1].Thickness);
    }
}
