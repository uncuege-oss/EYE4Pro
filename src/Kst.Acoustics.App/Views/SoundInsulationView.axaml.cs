using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Kst.Acoustics.App.Controls;
using Kst.Acoustics.App.ViewModels;

namespace Kst.Acoustics.App.Views;

public partial class SoundInsulationView : UserControl
{
    private static readonly DataFormat<string> LayerDragFormat =
        DataFormat.CreateStringApplicationFormat("eye4pro-m03-layer");
    private SoundInsulationLayerViewModel? _draggedLayer;

    public SoundInsulationView()
    {
        InitializeComponent();
        var model = new SoundInsulationViewModel();
        DataContext = model;
        model.DiscardNumberDrafts = () =>
        {
            foreach (var field in this.GetVisualDescendants().OfType<SoundInsulationNumberBox>()) field.DisplayValue();
            model.HasInvalidInput = false;
        };
        AddHandler(SoundInsulationNumberBox.ValidationChangedEvent, (_, _) =>
            model.HasInvalidInput = this.GetVisualDescendants().OfType<SoundInsulationNumberBox>().Any(field => field.IsInvalid));
        Section.LayerPicked += index => { if (index < model.Layers.Count) model.SelectedLayer = model.Layers[index]; };
        model.HasPendingNumberFields = () => this.GetVisualDescendants().OfType<SoundInsulationNumberBox>().Any(box => box.HasDraft);
        model.CommitNumberFields = () =>
        {
            var fields = this.GetVisualDescendants().OfType<SoundInsulationNumberBox>().ToArray();
            var invalid = fields.FirstOrDefault(box => !box.Commit());
            if (invalid is null) return true;
            invalid.BringIntoView();
            invalid.GetVisualDescendants().OfType<TextBox>().First().Focus();
            model.StatusMessage = "İşleme devam etmek için işaretli sayısal alanı düzeltin.";
            return false;
        };
        AddHandler(GotFocusEvent, (_, e) =>
        {
            if (e.Source is Control { DataContext: SoundInsulationLayerViewModel layer }) model.SelectedLayer = layer;
        }, RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is Control { DataContext: SoundInsulationLayerViewModel layer }
                && DataContext is SoundInsulationViewModel vm)
                vm.SelectedLayer = layer;
        }, RoutingStrategies.Tunnel);
    }

    private async void OpenLibrary_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SoundInsulationViewModel vm || TopLevel.GetTopLevel(this) is not Window owner) return;
        var library = new SoundInsulationLibraryWindow { DataContext = vm };
        vm.BeginLibraryEdit(library);
        try { await library.ShowDialog(owner); }
        finally { vm.EndLibraryEdit(); }
    }

    private async void BackToLauncher_OnClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is SoundInsulationWindow owner)
            await owner.RequestExitAsync(navigate: true);
    }

    private async void LayerDragHandle_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: SoundInsulationLayerViewModel layer } grip
            || !e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
        _draggedLayer = layer;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(LayerDragFormat, "layer"));
        try { await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move); }
        finally { _draggedLayer = null; }
    }

    private void LayerRow_OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = _draggedLayer is not null && e.DataTransfer.TryGetValue(LayerDragFormat) is not null
            ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void LayerRow_OnDrop(object? sender, DragEventArgs e)
    {
        if (_draggedLayer is not { } layer || DataContext is not SoundInsulationViewModel vm
            || sender is not Control { DataContext: SoundInsulationLayerViewModel target }
            || e.DataTransfer.TryGetValue(LayerDragFormat) is null) return;
        vm.MoveLayerTo(layer, vm.Layers.IndexOf(target));
        e.Handled = true;
    }
}
