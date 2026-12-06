using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.RoomModes;
using Kst.Acoustics.Core.RoomModes.Diffusers;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M06WorkflowTests
{
    [Fact]
    public async Task DecayOnlyEditRetainsSpectrumSelectionAndManualTarget()
    {
        using var vm = new RoomModesViewModel();
        var mode = vm.PageModes.First(m => m.Nx == 1 && m.Ny == 1 && m.Nz == 0);
        vm.SelectedMode = mode;
        vm.DiffuserTargetFrequency = 257.5;
        var modes = vm.Result!.Modes;
        var points = vm.PressurePoints;
        vm.Rt60 = 0.77;
        Assert.True(await vm.EnsureCurrentResultAsync());
        Assert.Same(modes, vm.Result!.Modes);
        Assert.Same(points, vm.PressurePoints);
        Assert.Equal(mode.Indices, vm.SelectedMode!.Indices);
        Assert.False(vm.FollowSelectedMode);
        Assert.Equal(257.5, vm.ActivePanelResult!.TargetFrequencyHz);
        vm.MaxFrequency = 650;
        Assert.True(await vm.EnsureCurrentResultAsync());
        Assert.Equal(mode.Indices, vm.SelectedMode!.Indices);
        Assert.Equal(257.5, vm.DiffuserTargetFrequency);
    }

    [Fact]
    public async Task InvalidOrPendingRoomCannotIssueRoomSpecificRecommendation()
    {
        using var vm = new RoomModesViewModel();
        vm.LengthYInput = null;
        Assert.False(vm.CalculateCommand.CanExecute(null));
        Assert.False(await vm.EnsureCurrentResultAsync());
        Assert.Empty(vm.PageModes);
        Assert.Null(vm.ActivePanelResult);
        vm.IndependentPanel = true;
        vm.DiffuserTargetFrequency = 800;
        Assert.True(vm.ActivePanelResult!.HasGeometry);
        Assert.False(vm.ActivePanelResult.HasRoomContext);
        vm.TemperatureInput = null;
        Assert.Null(vm.ActivePanelResult);
    }

    [Fact]
    public async Task SurfaceTracksDimensionsEvenWhenSelectedFrequencyIsUnchanged()
    {
        using var vm = new RoomModesViewModel();
        var first = vm.SelectedMode!;
        vm.LengthY = 4.4;
        Assert.True(await vm.EnsureCurrentResultAsync());
        Assert.Equal(first, vm.SelectedMode);
        Assert.Equal(4.4, vm.PressurePoints.Max(p => p.Y), 7);
    }

    [Fact]
    public async Task FilterAndPagingKeepIndependentCoincidentModesAccessible()
    {
        using var vm = new RoomModesViewModel();
        vm.ApplyInputChanges(() => { vm.LengthX = 4; vm.LengthY = 4; vm.LengthZ = 4; });
        Assert.True(await vm.EnsureCurrentResultAsync());
        Assert.Equal(vm.Result!.Modes.Count, vm.DistributionRows.Sum(b => b.Count));
        Assert.Equal(100, vm.PageModes.Count);
        vm.NextPageCommand.Execute(null);
        Assert.Equal(vm.Result.Modes[100], vm.PageModes.First());
        vm.PreviousPageCommand.Execute(null);
        vm.FrequencyFilter = 1;
        await WaitForFilter(vm);
        var triplet = vm.PageModes.Take(3).ToArray();
        Assert.True(RoomModeCalculator.AreCoincident(triplet[0].Frequency, triplet[2].Frequency));
        Assert.Equal(3, triplet.Select(m => m.Indices).Distinct().Count());
        foreach (var member in triplet)
        {
            vm.SelectedMode = member;
            Assert.Equal(member.Indices, vm.SelectedMode!.Indices);
        }
        vm.ModeTypeFilter = 2;
        vm.BelowSchroeder = true;
        await WaitForFilter(vm);
        Assert.NotEmpty(vm.PageModes);
        Assert.All(vm.PageModes, mode =>
        {
            Assert.Equal(RoomModeType.Tangential, mode.Type);
            Assert.True(mode.Frequency <= vm.Result.SchroederFrequency);
        });
        vm.ModeIndexQuery = "(3, 0, 0)";
        vm.GoToModeCommand.Execute(null);
        Assert.Equal("(3, 0, 0)", vm.SelectedMode!.Indices);
        Assert.Contains(vm.SelectedMode, vm.PageModes);
    }

    [Fact]
    public async Task SupersedingRoomCalculationPublishesOnlyLatestInput()
    {
        using var vm = new RoomModesViewModel();
        vm.ApplyInputChanges(() => { vm.LengthX = 10; vm.LengthY = 9; vm.LengthZ = 8; vm.MaxFrequency = 1900; });
        var superseded = vm.EnsureCurrentResultAsync();
        vm.MaxFrequency = 55;
        Assert.False(await superseded);
        Assert.True(await vm.EnsureCurrentResultAsync());
        Assert.NotEmpty(vm.Result!.Modes);
        Assert.All(vm.Result.Modes, m => Assert.True(m.Frequency <= 55));
        vm.MaxFrequency = 1900;
        vm.CancelCalculationCommand.Execute(null);
        Assert.False(vm.IsCalculating);
        Assert.False(vm.HasCurrentResult);
    }

    [Fact]
    public void PanelContextAndWarningsFollowActiveType()
    {
        using var vm = new RoomModesViewModel();
        vm.DiffuserTargetFrequency = 250;
        vm.DiffuserMaxDepthMm = 40;
        vm.ActiveDiffuserType = DiffuserType.Qrd1D;
        Assert.InRange(vm.ActivePanelResult!.RequiredMaxDepthMm, 390, 394);
        var skyline = vm.SkylineResult;
        vm.DiffuserPanelHeightMm = 800;
        Assert.Same(skyline, vm.SkylineResult);
        vm.ActiveDiffuserType = DiffuserType.Skyline2D;
        Assert.Same(skyline, vm.ActivePanelResult);
        Assert.InRange(vm.ActivePanelResult!.RequiredMaxDepthMm, 585, 590);
        Assert.Equal(new[] { 7, 11, 13, 17 }, vm.PrimeOrders);
        vm.PanelHeightInput = null;
        Assert.True(vm.HasValidPanelInputs);
        vm.ActiveDiffuserType = DiffuserType.Qrd1D;
        Assert.False(vm.HasValidPanelInputs);
        Assert.Null(vm.ActivePanelResult);
    }

    private static async Task WaitForFilter(RoomModesViewModel vm)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (vm.IsFiltering) await Task.Delay(10, timeout.Token);
    }
}
