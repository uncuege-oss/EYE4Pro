using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Kst.Acoustics.App.Controls;
using Kst.Acoustics.App.ViewModels;

namespace Kst.Acoustics.App.Views;

public partial class SoundInsulationView
{
    private async void ExpandGraph_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SoundInsulationViewModel viewModel || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        var plot = new SoundInsulationPlotControl { Margin = new Thickness(12) };
        plot.Bind(SoundInsulationPlotControl.ResultProperty, new Binding(nameof(viewModel.CalculationResult)) { Source = viewModel });
        plot.Bind(SoundInsulationPlotControl.FacadeProperty, new Binding(nameof(viewModel.CompositeResult)) { Source = viewModel });
        plot.Bind(SoundInsulationPlotControl.WorstFacadeBandProperty, new Binding(nameof(viewModel.WorstFacadeBand)) { Source = viewModel });
        plot.Bind(SoundInsulationPlotControl.ShowGlassReferenceProperty, new Binding(nameof(viewModel.ShowGlassReference)) { Source = viewModel });
        plot.Bind(SoundInsulationPlotControl.OverlayResultProperty, new Binding(nameof(viewModel.TmmOverlayResult)) { Source = viewModel });
        plot.Bind(SoundInsulationPlotControl.ComparisonResultsProperty, new Binding(nameof(viewModel.ComparisonCurves)) { Source = viewModel });
        var graph = new Window
        {
            Title = "Ses azaltım eğrileri",
            Content = plot,
            Width = Math.Max(640, owner.Bounds.Width),
            Height = Math.Max(480, owner.Bounds.Height - 55),
            MinWidth = 430,
            MinHeight = 300,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        await graph.ShowDialog(owner);
    }
}
