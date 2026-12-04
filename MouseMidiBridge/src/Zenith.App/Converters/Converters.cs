using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Zenith.Core.Diagnostics;

namespace Zenith.App.Converters;

/// <summary>Collapses an element when the bound string is null or whitespace.</summary>
public sealed class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>Converts booleans to Visibility. Pass "invert" to flip the result.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true;
        if (string.Equals(parameter as string, "invert", StringComparison.OrdinalIgnoreCase))
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public sealed class LogLevelToBrushConverter : IValueConverter
{
    public Brush InfoBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0x91, 0xA5, 0xC0));
    public Brush WarningBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0xFF, 0xB5, 0x47));
    public Brush ErrorBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0xFF, 0x64, 0x7C));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            LogLevel.Warning => WarningBrush,
            LogLevel.Error => ErrorBrush,
            _ => InfoBrush
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
