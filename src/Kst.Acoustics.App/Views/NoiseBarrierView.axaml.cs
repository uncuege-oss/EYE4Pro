using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.Views;

public partial class NoiseBarrierView : UserControl
{
    private bool _editPosted;

    public NoiseBarrierView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is not Control { DataContext: { } selected } || DataContext is not NoiseBarrierViewModel vm)
                return;
            if (selected is BarrierModel barrier) vm.SelectedBarrier = barrier;
            if (selected is NoiseSource source) vm.SelectedSource = source;
        }, RoutingStrategies.Tunnel);
    }

    private async void BackToLauncher_OnClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is NoiseBarrierWindow owner)
            await owner.RequestExitAsync(navigate: true);
    }

    private async void OpenLibrary_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NoiseBarrierViewModel vm && TopLevel.GetTopLevel(this) is Window owner)
            await new NoiseBarrierLibraryWindow(vm).ShowDialog(owner);
    }

    private void BarrierMaterial_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { DataContext: BarrierModel barrier, SelectedItem: NoiseBarrierMaterial selected }
            && DataContext is NoiseBarrierViewModel vm)
            vm.SetBarrierMaterial(barrier, selected);
    }

    private void Recalculate_OnValueChanged(object? sender, NumericUpDownValueChangedEventArgs e) => RequestBindingRefresh();

    private void Recalculate_OnSelectionChanged(object? sender, SelectionChangedEventArgs e) => RequestBindingRefresh();

    private void ProjectName_OnTextChanged(object? sender, TextChangedEventArgs e) => RequestBindingRefresh();

    private void Recalculate_OnClick(object? sender, RoutedEventArgs e) => RequestBindingRefresh();

    private void RequestBindingRefresh()
    {
        if (_editPosted) return;
        _editPosted = true;
        Dispatcher.UIThread.Post(() =>
        {
            _editPosted = false;
            if (DataContext is NoiseBarrierViewModel vm)
                vm.NoticePlanEdit();
        }, DispatcherPriority.Background);
    }
}
