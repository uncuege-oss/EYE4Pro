using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Kst.Acoustics.App.Controls;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.Views;

public partial class NoiseBarrierView
{
    private bool? _compact;
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (Workspace is null || ScenePanel is null || ResultTabs is null) return;
        bool compact = e.NewSize.Width < 920;
        if (_compact == compact) return;
        _compact = compact;
        Workspace.ColumnDefinitions = new ColumnDefinitions(compact ? "2*,3*" : "3*,5*,4*");
        Workspace.RowDefinitions = new RowDefinitions(compact ? "3*,2*" : "*");
        Grid.SetRow(ResultTabs, compact ? 1 : 0);
        Grid.SetColumn(ResultTabs, compact ? 0 : 2);
        Grid.SetColumnSpan(ResultTabs, compact ? 2 : 1);
    }

    private void FitScene_OnClick(object? sender, RoutedEventArgs e) => Scene?.Fit();
    private void PlanMode_OnClick(object? sender, RoutedEventArgs e) => SetPlanMode();
    private void PlanTool_OnChanged(object? sender, SelectionChangedEventArgs e) => SetPlanMode();
    private void SetPlanMode() => Scene?.SetMode(PlanToggle?.IsChecked == true,
        (NoiseBarrierPlanTool)Math.Max(0, PlanTools?.SelectedIndex ?? 0));

    private void DisplayMetric_OnChanged(object? sender, SelectionChangedEventArgs e) =>
        Scene?.SetMetric((NoiseBarrierDisplayMetric)Math.Max(0, MetricSelector?.SelectedIndex ?? 0),
            ThresholdSelector?.SelectedIndex switch { 1 => 2, 2 => 5, 3 => 10, _ => null });

    private void SelectLoudest_OnClick(object? sender, RoutedEventArgs e) => SelectExtreme(true);
    private void SelectLowestImprovement_OnClick(object? sender, RoutedEventArgs e) => SelectExtreme(false);

    private void SelectExtreme(bool loudest)
    {
        if (DataContext is not NoiseBarrierViewModel vm) return;
        var active = vm.DisplayedReceivers.Where(receiver => receiver.HasResult);
        var target = loudest ? active.MaxBy(receiver => receiver.TotalDbAWithBarrier) : active.MinBy(receiver => receiver.InsertionLoss);
        if (target is null) return;
        vm.SelectedReceiver = target;
        ReceiverTable.ScrollIntoView(target, null);
    }

    private void ReceiverEnabled_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: ReceiverPoint receiver } && DataContext is NoiseBarrierViewModel vm)
            vm.SetReceiverEnabledCommand.Execute(receiver);
    }
}
