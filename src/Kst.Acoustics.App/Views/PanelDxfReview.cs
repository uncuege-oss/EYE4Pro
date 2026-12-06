using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kst.Acoustics.App.Controls;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.PanelDesign;

namespace Kst.Acoustics.App.Views;

internal sealed class PanelDxfReview
{
    public static async Task<DxfAnalysisResult?> ShowAsync(Window owner,string target,DxfAnalysisResult parsed,CancellationToken token)
    {
        var dialog = new Window { Title = $"DXF · {target}", Width = 730, Height = 650, MinWidth = 480, MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var root = new DockPanel { Margin = new Thickness(18) };
        var footer = new StackPanel { Orientation=Orientation.Horizontal, Spacing=12, HorizontalAlignment=HorizontalAlignment.Right };
        var ok = new Button { Content=$"{target} katmanına uygula", IsEnabled=!parsed.HasGeometryErrors && parsed.HoleCount>0 };
        var cancel = new Button { Content="Vazgeç" };
        footer.Children.Add(ok); footer.Children.Add(cancel); DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);
        var body = new StackPanel { Spacing=10 };
        var choices = new List<(string Label,double Scale)> { ("Milimetre",.001),("Santimetre",.01),("Metre",1),("İnç",.0254),("Fit",.3048) };
        if (!choices.Any(c=>Math.Abs(c.Scale-parsed.UnitScaleToMeters)<1e-12)) choices.Add(($"Algılanan ({parsed.UnitScaleToMeters:G6} m)",parsed.UnitScaleToMeters));
        var units = new ComboBox { ItemsSource=choices.Select(c=>c.Label).ToArray(),SelectedIndex=choices.FindIndex(c=>Math.Abs(c.Scale-parsed.UnitScaleToMeters)<1e-12) };
        body.Children.Add(new TextBlock { Text=parsed.UnitDetected ? "Çizim birimi" : "Çizim birimi belirtilmemiş. Ölçüleri kontrol ederek birimi seçin.",TextWrapping=TextWrapping.Wrap });
        body.Children.Add(units);
        var preview = new PanelContourView { Analysis=parsed,Height=210 };
        body.Children.Add(preview);
        var measures = new TextBlock { TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.Bold };
        var quality = new TextBlock { TextWrapping=TextWrapping.Wrap };
        body.Children.Add(measures); body.Children.Add(quality);
        var selected = parsed;
        void Refresh()
        {
            selected = parsed.WithUnitScale(choices[units.SelectedIndex].Scale);
            string size=selected.PanelBounds is { } b ? $"{(b.MaxX-b.MinX)*selected.UnitScaleToMeters*1000:G6} × {(b.MaxY-b.MinY)*selected.UnitScaleToMeters*1000:G6} mm · " : "";
            measures.Text = $"{size}{selected.TotalAreaSquareMeters:G6} m² · {selected.HoleCount} açıklık · açık alan %{selected.OpenAreaRatio*100:G5} · eşdeğer çap {selected.EquivalentRadiusMeters*2000:G5} mm";
            quality.Text = string.Join("\n", parsed.DiagnosticMessages.Concat(PanelDesignViewModel.BuildDxfQualityItems(selected)));
        }
        Refresh(); units.SelectionChanged+=(_,_)=>Refresh();
        cancel.Click+=(_,_)=>dialog.Close(); ok.Click+=(_,_)=>dialog.Close(selected);
        root.Children.Add(new ScrollViewer { Content=body }); dialog.Content=root;
        token.ThrowIfCancellationRequested();
        using var stop=token.Register(()=>Dispatcher.UIThread.Post(()=>{if(dialog.IsVisible) dialog.Close();}));
        return await dialog.ShowDialog<DxfAnalysisResult?>(owner);
    }
}
