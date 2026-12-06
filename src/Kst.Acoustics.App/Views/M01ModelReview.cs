using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kst.Acoustics.Core.Geometry;
using Kst.Acoustics.Core.Projects;

namespace Kst.Acoustics.App.Views;

internal sealed record ModelLocation(string Text, int? Surface = null, AcousticPoint? Point = null)
{
    public override string ToString() => Text;
}

internal static class M01ModelReview
{
    internal static async Task<ModelLocation?> ShowAsync(Window owner, AcousticsProject project, Action<double> confirmVolume)
    {
        if (!owner.IsEnabled) return null;
        owner.IsEnabled = false;
        (string Summary, RoomVolumeEstimate Estimate, List<ModelLocation> Locations) review;
        try { review = await Task.Run(() => Inspect(project)); }
        finally { owner.IsEnabled = true; }
        if (!owner.IsVisible) return null;
        var dialog = new Window
        {
            Title = "M01 · Model kontrolü", Width = 600, Height = 435, MinWidth = 360, MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var root = new DockPanel { Margin = new Thickness(18), LastChildFill = true };
        var info = new StackPanel { Spacing = 8, Margin = new Thickness(0,0,0,10) };
        info.Children.Add(new TextBlock { Text = project.Name, FontSize = 18, FontWeight = FontWeight.SemiBold });
        info.Children.Add(new TextBlock { Text = review.Summary, TextWrapping = TextWrapping.Wrap });
        var volume = new NumericUpDown { Minimum = 0.001m, Maximum = 1_000_000_000m, FormatString = "0.###",
            Value = (decimal)Math.Clamp(double.IsFinite(project.RoomVolume) && project.RoomVolume > 0
                    ? project.RoomVolume : review.Estimate.VolumeM3, 0.001, 1e9), Width = 122 };
        var use = new Button { Content = "Hacmi onayla" };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        use.Click += (_, _) =>
        {
            if (volume.Value is not > 0) return;
            confirmVolume((double)volume.Value.Value);
            status.Text = $"Onaylanan hava hacmi {volume.Value:N2} m³.";
        };
        info.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new TextBlock { Text = "Hava hacmi (m³)", VerticalAlignment = VerticalAlignment.Center }, volume, use } });
        info.Children.Add(status);
        info.Children.Add(new TextBlock { Text = review.Locations.Count == 0 ? "Kabuk ve nokta denetiminde sorun bulunmadı." :
            "Geometride görmek için bir satır seçin.", FontWeight = FontWeight.SemiBold });
        DockPanel.SetDock(info, Dock.Top);
        root.Children.Add(info);
        var done = new Button { Content = "Kapat", HorizontalAlignment = HorizontalAlignment.Right };
        done.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(done, Dock.Bottom);
        root.Children.Add(done);
        var list = new ListBox { ItemsSource = review.Locations };
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ModelLocation loc) dialog.Close(loc); };
        root.Children.Add(list);
        dialog.Content = root;
        return await dialog.ShowDialog<ModelLocation?>(owner);
    }

    internal static (string Summary, RoomVolumeEstimate Estimate, List<ModelLocation> Locations) Inspect(AcousticsProject project)
    {
        var locations = new List<ModelLocation>();
        var surfaces = project.Surfaces;
        var estimate = RoomVolumeCalculator.Estimate(surfaces, project.Unit);
        var boundaries = RoomVolumeCalculator.CountOpenEdgesBySurface(surfaces, project.Unit);
        foreach (var face in surfaces)
            if (boundaries.TryGetValue(face.Id, out var count))
                locations.Add(new($"{face.Name} · {count} açık veya ikiden fazla yüzeyle ortak kenar", face.Id));
        var closed = estimate.Origin == RoomVolumeOrigin.ClosedMesh;
        if (closed)
            foreach (var point in project.Sources.Concat(project.Receivers))
                if (!RoomPointLocator.IsInside(point.Position, surfaces))
                    locations.Add(new($"{(point.Type == AcousticPointType.Source ? "Kaynak" : "Alıcı")} {point.Label} · oda dışında", Point: point));
        var scale = ProjectScalingService.GetMetersPerUnit(project.Unit);
        var vertices = surfaces.SelectMany(s => s.Vertices).Where(v =>
            double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z)).ToArray();
        string bounds = vertices.Length == 0 ? "—" : $"{(vertices.Max(v=>v.X)-vertices.Min(v=>v.X))*scale:N2} × {(vertices.Max(v=>v.Y)-vertices.Min(v=>v.Y))*scale:N2} × {(vertices.Max(v=>v.Z)-vertices.Min(v=>v.Z))*scale:N2} m";
        string origin = (project.VolumeOrigin ?? estimate.Origin) switch
        {
            RoomVolumeOrigin.ClosedMesh => "kapalı kabuk", RoomVolumeOrigin.UserProvided => "kullanıcının onayladığı hacim",
            RoomVolumeOrigin.SourceModel => "kaynak salon modeli", _ => "sınır kutusu tahmini"
        };
        string unit = project.Unit switch { Core.Importing.SurfaceImportUnit.Meters => "m", Core.Importing.SurfaceImportUnit.Centimeters => "cm",
            Core.Importing.SurfaceImportUnit.Millimeters => "mm", Core.Importing.SurfaceImportUnit.Feet => "ft", _ => "in" };
        string summary = $"Çizim birimi {unit} · Dış ölçüler {bounds}\nHacim kaynağı: {origin}. " +
            (closed ? "Oda kabuğu kapalı." : "Kapalı kabuk doğrulanamadı. Noktaların içeride olduğu doğrulanamıyor.");
        return (summary, estimate, locations);
    }
}
