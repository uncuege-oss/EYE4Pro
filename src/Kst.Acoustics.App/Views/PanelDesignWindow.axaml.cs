using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Kst.Acoustics.App.ViewModels;

namespace Kst.Acoustics.App.Views;

public partial class PanelDesignWindow : Window
{
    private readonly Func<Window> _returnTo;
    private readonly PanelDesignViewModel _vm;
    private bool _allowClose, _decisionOpen;
    private string? _numericHint;
    private NumericUpDown? _hintedField;

    public PanelDesignWindow() : this(() => new LauncherWindow()) { }
    public PanelDesignWindow(Func<Window> returnTo, string? initialFile = null)
    {
        InitializeComponent();
        _returnTo = returnTo;
        DataContext = _vm = new PanelDesignViewModel { DialogOwner = this };
        AddHandler(TextBox.TextChangedEvent, OnNumericTextChanged, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(InputElement.LostFocusEvent, OnNumericLostFocus, RoutingStrategies.Tunnel, handledEventsToo: true);
        Opened += async (_, _) =>
        {
            if (initialFile is not null) await _vm.OpenInitialFileAsync(initialFile);
            await _vm.StartRecoveryAsync(this, initialFile is null);
        };
        Closing += OnClosing;
        Closed += (_, _) => _vm.EndSession();
    }

    private void OnNumericTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (e.Source is TextBox { IsFocused: true } editor && editor.FindAncestorOfType<NumericUpDown>() is { } field)
            CheckNumericText(field, editor.Text);
    }

    private void OnNumericLostFocus(object? sender, RoutedEventArgs e)
    {
        if (e.Source is TextBox editor && editor.FindAncestorOfType<NumericUpDown>() is { } field)
            CheckNumericText(field, editor.Text);
    }

    private void CheckNumericText(NumericUpDown field, string? text)
    {
        if (decimal.TryParse(text, field.ParsingNumberStyle, field.NumberFormat, out var value)
            && value >= field.Minimum && value <= field.Maximum)
        {
            if (_hintedField == field && _numericHint == _vm.StatusMessage) _vm.StatusMessage = "";
            if (_hintedField == field) _hintedField = null;
            return;
        }

        var label = (field.Parent as Grid)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "Bu alan";
        string Format(decimal number) => number.ToString("0.############################", field.NumberFormat);
        var active = field.Value is { } current ? $" Hesapta kullanılan değer {Format(current)}." : "";
        _numericHint = $"{label} için {Format(field.Minimum)} ile {Format(field.Maximum)} arasında bir sayı girin.{active}";
        _hintedField = field;
        _vm.StatusMessage = _numericHint;
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        await RequestExitAsync(false);
    }

    private async void BackToLauncher_OnClick(object? sender, RoutedEventArgs e) => await RequestExitAsync(true);

    private async Task RequestExitAsync(bool navigate)
    {
        if (_decisionOpen) return;
        _decisionOpen = true;
        try
        {
            if (!await _vm.ConfirmLeaveAsync()) return;
            await _vm.FinishClosingAsync();
            _allowClose = true;
            if (navigate)
            {
                var next = _returnTo();
                WindowNavigation.CopyPlacement(this, next);
                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                    desktop.MainWindow = next;
                next.Show();
            }
            // Leave the original Closing event before requesting the approved close.
            Avalonia.Threading.Dispatcher.UIThread.Post(Close);
        }
        finally { _decisionOpen = false; }
    }
}

internal static class PanelDecision
{
    internal static async Task<int> Ask(Window owner, string title, string message, params string[] choices)
    {
        var dialog = new Window { Title = title, Width = 540, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var content = new StackPanel { Margin = new Thickness(22), Spacing = 18 };
        content.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < choices.Length; i++)
        {
            int answer = i + 1;
            var button = new Button { Content = choices[i], Margin = new Thickness(0,0,8,4) };
            button.Click += (_, _) => dialog.Close(answer);
            actions.Children.Add(button);
        }
        content.Children.Add(actions);
        dialog.Content = content;
        return await dialog.ShowDialog<int>(owner);
    }
}
