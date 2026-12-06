using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using Kst.Acoustics.App.ViewModels;

namespace Kst.Acoustics.App.Views;

public partial class SoundInsulationWindow : Window
{
    private readonly Func<Window> _returnTo;
    private readonly SoundInsulationViewModel _viewModel;
    private bool _allowClose;
    private bool _checkingClose;

    public SoundInsulationWindow() : this(() => new LauncherWindow()) { }

    public SoundInsulationWindow(Func<Window> returnTo, string? projectPath = null)
    {
        _returnTo = returnTo;
        InitializeComponent();
        _viewModel = (SoundInsulationViewModel)((SoundInsulationView)Content!).DataContext!;
        _viewModel.DialogOwner = this;
        if (projectPath is not null) Opened += async (_, _) => await _viewModel.OpenProjectPathAsync(projectPath);
        AddShortcuts();
        Title = _viewModel.DocumentTitle;
        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SoundInsulationViewModel.DocumentTitle)) Title = _viewModel.DocumentTitle;
        };
        Closing += OnClosing;
        Closed += (_, _) => _viewModel.Dispose();
    }

    private void AddShortcuts()
    {
        var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        Add(Key.N, command, _viewModel.NewProjectCommand);
        Add(Key.O, command, _viewModel.OpenProjectCommand);
        Add(Key.S, command, _viewModel.SaveProjectCommand);
        Add(Key.S, command | KeyModifiers.Shift, _viewModel.SaveProjectAsCommand);
        Add(Key.Z, command, _viewModel.UndoCommand);
        Add(Key.Y, command, _viewModel.RedoCommand);
        Add(Key.Z, command | KeyModifiers.Shift, _viewModel.RedoCommand);
        Add(Key.D, command, _viewModel.DuplicateLayerCommand);
        Add(Key.Up, command | KeyModifiers.Shift, _viewModel.MoveLayerUpCommand);
        Add(Key.Down, command | KeyModifiers.Shift, _viewModel.MoveLayerDownCommand);
        Add(Key.Enter, command, _viewModel.CalculateCommand);

        void Add(Key key, KeyModifiers modifiers, System.Windows.Input.ICommand action) =>
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(key, modifiers), Command = action });
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose || (!_viewModel.IsDirty && !_viewModel.HasPendingInputs)) return;
        e.Cancel = true;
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
        catch (Exception ex) { _viewModel.StatusMessage = $"Pencere kapatılamadı. {ex.Message}"; }
        finally { _checkingClose = false; }
    }
}
