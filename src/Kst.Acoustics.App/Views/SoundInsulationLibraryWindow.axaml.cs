using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.Globalization;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.Views;

public partial class SoundInsulationLibraryWindow : Window
{
    private bool _discardDraft;
    private bool _restoringSelection;

    public SoundInsulationLibraryWindow()
    {
        InitializeComponent();
        Closing += (_, args) =>
        {
            if (!_discardDraft && DataContext is SoundInsulationViewModel vm
                && (!CommitNumericDraft(vm) || !vm.CommitLibraryEdit()))
                args.Cancel = true;
        };
    }

    private void Close_OnClick(object? sender, RoutedEventArgs e) => Close();

    private void MaterialSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_restoringSelection || DataContext is not SoundInsulationViewModel vm || sender is not DataGrid grid ||
            grid.SelectedItem is not SoundInsulationMaterial next || ReferenceEquals(vm.SelectedCatalogMaterial, next)) return;
        var previous = vm.SelectedCatalogMaterial;
        if (previous is null || !vm.Catalog.Contains(previous) || CommitNumericDraft(vm))
        {
            vm.SelectedCatalogMaterial = next;
            return;
        }
        _restoringSelection = true;
        try { grid.SelectedItem = previous; }
        finally { _restoringSelection = false; }
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e)
    {
        _discardDraft = true;
        Close();
    }

    private bool CommitNumericDraft(SoundInsulationViewModel vm)
    {
        if (vm.SelectedCatalogMaterial is not { IsBuiltIn: false } material) return true;
        var peopleCulture = CultureInfo.GetCultureInfo("tr-TR");
        var values = new List<(string Field, double Value)>();
        foreach (var editor in this.GetVisualDescendants().OfType<TextBox>())
        {
            if (editor.Tag is not string field) continue;
            var text = editor.Text;
            if ((!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
                    && !double.TryParse(text, NumberStyles.Float, peopleCulture, out value)
                    && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                || !double.IsFinite(value))
            {
                vm.LibraryStatus = $"{material.Name} · {field} alanına geçerli bir sayı girin.";
                editor.Focus();
                return false;
            }
            values.Add((field, value));
        }

        var candidate = material.Copy();
        foreach (var (field, value) in values) SetNumber(candidate, field, value);
        if (SoundInsulationLibraryService.GetMaterialValidationError(candidate) is { } error)
        {
            vm.LibraryStatus = $"{material.Name} · {error}";
            return false;
        }
        foreach (var (field, value) in values) SetNumber(material, field, value);
        return true;
    }

    private static void SetNumber(SoundInsulationMaterial material, string field, double value)
    {
        switch (field)
        {
            case nameof(SoundInsulationMaterial.Density): material.Density = value; break;
            case nameof(SoundInsulationMaterial.YoungModulus): material.YoungModulus = value; break;
            case nameof(SoundInsulationMaterial.PoissonRatio): material.PoissonRatio = value; break;
            case nameof(SoundInsulationMaterial.LossFactor): material.LossFactor = value; break;
            case nameof(SoundInsulationMaterial.FlowResistivity): material.FlowResistivity = value; break;
            case nameof(SoundInsulationMaterial.Porosity): material.Porosity = value; break;
            case nameof(SoundInsulationMaterial.Tortuosity): material.Tortuosity = value; break;
            case nameof(SoundInsulationMaterial.ViscousLengthUm): material.ViscousLengthUm = value; break;
            case nameof(SoundInsulationMaterial.ThermalLengthUm): material.ThermalLengthUm = value; break;
            case nameof(SoundInsulationMaterial.DynamicStiffness): material.DynamicStiffness = value; break;
        }
    }
}
