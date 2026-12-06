using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;

namespace Kst.Acoustics.App.Controls;

/// <summary>Shows the exact project value and commits each completed numeric edit once.</summary>
public sealed class SoundInsulationNumberBox : StackPanel
{
    public static readonly RoutedEvent<RoutedEventArgs> ValidationChangedEvent =
        RoutedEvent.Register<SoundInsulationNumberBox, RoutedEventArgs>("ValidationChanged", RoutingStrategies.Bubble);
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<SoundInsulationNumberBox, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get; set; }
    public double Maximum { get; set; } = double.MaxValue;
    public double Increment { get; set; } = 1;
    private readonly TextBox _input = new();
    private readonly TextBlock _error = new() { IsVisible = false, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap };
    private string _displayed = "";
    public bool HasDraft => (_input.Text ?? "") != _displayed;
    public bool IsInvalid => _error.IsVisible;

    public SoundInsulationNumberBox()
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        line.Children.Add(_input);
        for (int i = 0; i < 2; i++)
        {
            int sign = i == 0 ? -1 : 1;
            var button = new RepeatButton { Content = sign < 0 ? "−" : "+", Padding = new Thickness(6, 1),
                VerticalAlignment = VerticalAlignment.Stretch, Focusable = false };
            AutomationProperties.SetName(button, sign < 0 ? "Değeri azalt" : "Değeri artır");
            button.Click += (_, _) => Step(sign);
            Grid.SetColumn(button, i + 1);
            line.Children.Add(button);
        }
        Children.Add(line);
        Children.Add(_error);
        _input.LostFocus += (_, _) => Commit();
        _input.TextChanged += (_, _) =>
        {
            if (HasDraft) ShowValidation(!TryRead(out _));
            else if (_error.IsVisible) ShowValidation(false);
        };
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None) { Commit(); e.Handled = true; }
            if (e.Key == Key.Escape) { DisplayValue(); e.Handled = true; }
            if ((e.Key is Key.Up or Key.Down) && e.KeyModifiers == KeyModifiers.None)
            { Step(e.Key == Key.Up ? 1 : -1); e.Handled = true; }
        };
        AttachedToVisualTree += (_, _) => { AutomationProperties.SetName(_input, AutomationProperties.GetName(this)); DisplayValue(); };
    }

    private void Step(int sign)
    {
        if (!Commit()) return;
        SetCurrentValue(ValueProperty, Math.Clamp(Value + sign * Increment, Minimum, Maximum));
        DisplayValue();
    }

    public bool Commit()
    {
        if (!HasDraft) return true;
        if (!TryRead(out var value))
        {
            ShowValidation(true);
            return false;
        }
        SetCurrentValue(ValueProperty, value);
        DisplayValue();
        return true;
    }

    private bool TryRead(out double value) =>
        (double.TryParse(_input.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
         double.TryParse(_input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) &&
        double.IsFinite(value) && value >= Minimum && value <= Maximum;

    private void ShowValidation(bool invalid)
    {
        if (_error.IsVisible == invalid) return;
        _error.Text = invalid ? $"{Minimum:G}–{Maximum:G} aralığında bir sayı girin. Son uygulanan değer {Value:G}." : "";
        _error.IsVisible = invalid;
        RaiseEvent(new RoutedEventArgs(ValidationChangedEvent));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty) DisplayValue();
    }

    public void DisplayValue()
    {
        _displayed = Value.ToString("R", CultureInfo.CurrentCulture);
        _input.Text = _displayed;
        ShowValidation(false);
    }
}
