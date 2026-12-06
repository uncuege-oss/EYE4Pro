using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Kst.Acoustics.App.ViewModels;

namespace Kst.Acoustics.App.Views;

public partial class RoomModesWindow : Window
{
    public RoomModesWindow() : this(() => new LauncherWindow()) { }

    public RoomModesWindow(Func<Window> returnTo)
    {
        InitializeComponent();
        var vm = new RoomModesViewModel { DialogOwner = this };
        vm.RequestClose = () =>
        {
            var next = returnTo();
            WindowNavigation.CopyPlacement(this, next);
            if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.MainWindow = next;
            next.Show();
            Close();
        };
        Closed += (_, _) => vm.Dispose();
        DataContext = vm;
    }
}
