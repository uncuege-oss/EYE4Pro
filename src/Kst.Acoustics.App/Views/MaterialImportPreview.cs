using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.Views;

internal static class MaterialImportPreview
{
    public static async Task<SoundInsulationMaterialImportResult?> ChooseAsync(Window owner, string file, string project,
        IReadOnlyList<SoundInsulationMaterialImportResult> sheets, IReadOnlyList<SoundInsulationMaterial> catalog)
    {
        var dialog = new Window
        {
            Title = "Malzeme aktarım önizlemesi", Width = 660, Height = 505,
            MinWidth = 400, MinHeight = 320, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var sheet = new ComboBox { ItemsSource = sheets.Select(s => s.Sheet).ToArray(), SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var details = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var accept = new Button { Content = "Kütüphaneye aktar" };
        var cancel = new Button { Content = "Vazgeç" };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(cancel);
        actions.Children.Add(accept);
        var layout = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions);
        var body = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 0, 10) };
        body.Children.Add(new TextBlock { Text = $"{file}\nAçık proje: {project}\nHedef: Ortak M03 malzeme kütüphanesi", TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = "Aktarılacak sayfa" });
        body.Children.Add(sheet);
        body.Children.Add(details);
        layout.Children.Add(new ScrollViewer { Content = body });
        dialog.Content = layout;
        sheet.SelectionChanged += (_, _) => Refresh();
        accept.Click += (_, _) => dialog.Close(sheets[sheet.SelectedIndex]);
        cancel.Click += (_, _) => dialog.Close(null);
        Refresh();
        return await dialog.ShowDialog<SoundInsulationMaterialImportResult?>(owner);

        void Refresh()
        {
            if (sheet.SelectedIndex < 0) return;
            var data = sheets[sheet.SelectedIndex];
            var ids = catalog.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var accepted = data.Rows.Where(r => ids.Add(r.Material.Id)).ToArray();
            int duplicates = data.Rows.Count - accepted.Length;
            var samples = accepted.Take(3).Select(r =>
                $"Satır {r.RowNumber} · {r.Material.Name} [{r.Material.Id}] · {r.Material.Density:G} kg/m³ · {r.Material.YoungModulus:G} Pa");
            details.Text = $"Sütun eşleşmeleri\n{data.ColumnSummary}\n\n{accepted.Length} yeni malzeme · {duplicates} yinelenen kimlik\n" +
                string.Join("\n", samples) + (data.Warnings.Count == 0 ? "" : "\n\n" + string.Join("\n", data.Warnings));
            accept.IsEnabled = accepted.Length != 0;
        }
    }
}
