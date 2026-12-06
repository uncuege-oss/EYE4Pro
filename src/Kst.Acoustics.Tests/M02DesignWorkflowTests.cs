using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.PanelDesign;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M02DesignWorkflowTests
{
    [Fact]
    public async Task DesignFileReopensTheSameStackGeometryAndCalculation()
    {
        var vm = new PanelDesignViewModel();
        vm.DiffuseModelName = vm.DiffuseOptions[1];
        vm.DesignName = "Kayıt sınaması";
        vm.AddPerforatedLayerCommand.Execute(null);
        var rear = vm.Layers[^1];
        string text = PanelTemplateDxfBuilder.Build600x600MillimeterTemplate();
        rear.SetDesignDxf(new DxfPanelParser().Parse(text).WithUnitScale(.01), text);
        vm.MoveUpCommand.Execute(rear);
        vm.Layers[1].IsIncludedInCalculation=false;
        vm.AddFabricLayerCommand.Execute(null);
        vm.Layers[^1].FabricMountName = "Serbest asılı";
        vm.Layers[^1].Thickness = .3;
        vm.UseMeasuredScattering = true;
        vm.ScatteringBandsText = "0 0 0 0 0 0 0 0";
        vm.ScatteringSource = "Deney";
        var file = vm.CaptureDocument();
        string path = Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".e4p02");
        try
        {
            await PanelDesignViewModel.WriteDocumentAsync(path,file);
            var loaded = await PanelDesignViewModel.ReadDocumentAsync(path);
            Assert.Equal(file.Name,loaded.Name);
            Assert.Equal(file.DiffuseModel,loaded.DiffuseModel);
            Assert.Equal(file.ScatteringSource,loaded.ScatteringSource);
            Assert.True(loaded.UseMeasuredScattering);
            Assert.Equal(file.Layers.Select(l=>(l.Kind,l.Name,l.Included,l.Thickness)),loaded.Layers.Select(l=>(l.Kind,l.Name,l.Included,l.Thickness)));
            Assert.Equal(25,loaded.Layers[2].Analysis!.HoleCount);
            Assert.Equal(.01,loaded.Layers[2].UnitScale);
            Assert.Equal(file.Layers[2].Analysis!.Quality!.ConfidenceScore,loaded.Layers[2].Analysis!.Quality!.ConfidenceScore);
            Assert.Equal(FabricMounting.FreelySuspended,loaded.Layers[^1].Mounting);
            PanelDesignCalculation Calculate(PanelDesignFile doc) => TmmCalculator.CalculateDesign(doc.Layers.Where(l=>l.Included).Select(l=>l.CreateModel()).ToArray(),DiffuseFieldModel.ExtendedReaction);
            var before=Calculate(file); var after=Calculate(loaded);
            Assert.Equal(before.Nrc,after.Nrc);
            Assert.Equal(before.AlphaW,after.AlphaW);
            Assert.Equal(before.Curve.ToArray(),after.Curve.ToArray());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ImportedGeometrySurvivesEditingTogglingRemovalAndUndo()
    {
        var vm = new PanelDesignViewModel();
        vm.AddPerforatedLayerCommand.Execute(null);
        var rear=vm.Layers[^1];
        var text=PanelTemplateDxfBuilder.Build600x600MillimeterTemplate();
        rear.SetDesignDxf(new DxfPanelParser().Parse(text),text);
        Assert.False(vm.Layers[0].UsesCustomOpenings);
        rear.HoleDiameter += .5;
        Assert.Equal(25,rear.CustomOpeningCount);
        rear.IsIncludedInCalculation=false;
        Assert.DoesNotContain("100/100",vm.DxfQualitySummary);
        rear.IsIncludedInCalculation=true;
        Assert.Contains("100/100",vm.DxfQualitySummary);
        vm.ConvertPatternCommand.Execute(rear);
        Assert.False(rear.UsesCustomOpenings);
        vm.UndoCommand.Execute(null);
        Assert.Equal(25,vm.Layers[^1].CustomOpeningCount);
        vm.DuplicateCommand.Execute(vm.Layers[^1]);
        Assert.Equal(25,vm.Layers[^1].CustomOpeningCount);
        vm.RemoveLayerCommand.Execute(vm.Layers[^1]);
        Assert.Equal(4,vm.Layers.Count);
        vm.UndoCommand.Execute(null);
        Assert.Equal(5,vm.Layers.Count);
        Assert.Equal(25,vm.Layers[^1].CustomOpeningCount);
    }

    [Fact]
    public async Task MalformedProjectIsRejectedBeforeCurrentDesignIsTouched()
    {
        var vm = new PanelDesignViewModel();
        var original = vm.CaptureDocument();
        var bad = original with { Version=7 };
        string path = Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".e4p02");
        try
        {
            await PanelDesignViewModel.WriteDocumentAsync(path,bad);
            await Assert.ThrowsAsync<InvalidDataException>(()=>PanelDesignViewModel.ReadDocumentAsync(path));
            Assert.Equal(original.Name,vm.DesignName);
            Assert.Equal(3,vm.Layers.Count);
        }
        finally { File.Delete(path); }
    }
}
