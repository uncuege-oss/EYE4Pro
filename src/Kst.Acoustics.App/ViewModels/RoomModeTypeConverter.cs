using System.Globalization;
using Avalonia.Data.Converters;
using Kst.Acoustics.Core.RoomModes;

namespace Kst.Acoustics.App.ViewModels;

public sealed class RoomModeTypeConverter : IValueConverter
{
    public static RoomModeTypeConverter Instance { get; } = new();
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is RoomModeType type ? RoomModesViewModel.LocalizedModeType(type) : "—";
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
