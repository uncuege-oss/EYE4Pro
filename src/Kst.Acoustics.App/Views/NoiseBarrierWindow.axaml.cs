using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using Kst.Acoustics.App.ViewModels;

namespace Kst.Acoustics.App.Views;

public partial class NoiseBarrierWindow : Window
{
    private readonly Func<Window> _returnTo;
    private readonly NoiseBarrierViewModel _viewModel;
    private bool _allowClose;
    private bool _checkingClose;

    public NoiseBarrierWindow() : this(() => new LauncherWindow()) { }

    public NoiseBarrierWindow(Func<Window> returnTo)
    {
        _returnTo = returnTo;
        InitializeComponent();
        DataContext = _viewModel = new NoiseBarrierViewModel { DialogOwner = this };
        Title = _viewModel.DocumentTitle;
        _viewModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(NoiseBarrierViewModel.DocumentTitle))
                Title = _viewModel.DocumentTitle;
        };
        Opened += (_, _) => _viewModel.SchedulePreview();
        Closing += OnClosing;
        Closed += (_, _) => _viewModel.Dispose();
        AddShortcuts();
    }

    private void AddShortcuts()
    {
        var cmd = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        Add(Key.N, cmd, _viewModel.NewProjectCommand);
        Add(Key.O, cmd, _viewModel.LoadProjectCommand);
        Add(Key.S, cmd, _viewModel.SaveProjectCommand);
        Add(Key.S, cmd | KeyModifiers.Shift, _viewModel.SaveProjectAsCommand);
        Add(Key.Z, cmd, _viewModel.UndoCommand);
        Add(Key.Y, cmd, _viewModel.RedoCommand);
        Add(Key.Z, cmd | KeyModifiers.Shift, _viewModel.RedoCommand);
        Add(Key.Enter, cmd, _viewModel.CalculateCommand);

        void Add(Key key, KeyModifiers modifiers, System.Windows.Input.ICommand action) =>
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(key, modifiers), Command = action });
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (_allowClose) return;
        _viewModel.CommitPendingEdits();
        if (!_viewModel.IsDirty) return;
        args.Cancel = true;
        await RequestExitAsync(navigate: false);
    }

    internal async Task RequestExitAsync(bool navigate)
    {
        if (_checkingClose || _allowClose) return;
        _checkingClose = true;
        try
        {
            if (!await _viewModel.ConfirmLeaveAsync()) return;
            if (navigate)
            {
                var next = _returnTo();
                WindowNavigation.CopyPlacement(this, next);
                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                    desktop.MainWindow = next;
                next.Show();
            }
            _allowClose = true;
            Dispatcher.UIThread.Post(Close);
        }
        catch (Exception ex) { _viewModel.FileStatusText = $"Pencere kapatılamadı. {ex.Message}"; }
        finally { _checkingClose = false; }
    }
}
