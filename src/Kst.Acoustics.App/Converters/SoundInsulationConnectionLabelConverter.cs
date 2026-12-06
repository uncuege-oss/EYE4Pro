using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.Converters;

public sealed class SoundInsulationConnectionLabelConverter : IValueConverter
{
    public static SoundInsulationConnectionLabelConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string type ? SoundInsulationReportService.ConnectionLabel(type) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
