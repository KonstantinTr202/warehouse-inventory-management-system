using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Desktop.Infrastructure;

public static class StatusColors
{
    public static Color Get(StockStatus status)
    {
        return status switch
        {
            StockStatus.Empty => Color.FromRgb(125, 132, 173),
            StockStatus.Critical => Color.FromRgb(255, 92, 122),
            StockStatus.Low => Color.FromRgb(255, 200, 61),
            StockStatus.Full => Color.FromRgb(122, 90, 248),
            _ => Color.FromRgb(62, 139, 255)
        };
    }
}

public class StatusBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        var color = StatusColors.Get((StockStatus)value);
        if (parameter is string alpha)
        {
            color.A = byte.Parse(alpha);
        }

        return new SolidColorBrush(color);
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        var flag = value is bool b && b;
        if (parameter is string invert && invert == "invert")
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        return value is null ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
