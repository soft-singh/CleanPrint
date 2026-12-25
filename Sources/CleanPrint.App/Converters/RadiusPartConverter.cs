using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CleanPrint.App.Converters;

/// <summary>Takes a CornerRadius and keeps only some of its corners, shrunk by <c>Inset</c> (the border width), so a part sitting INSIDE a rounded border follows its curve.
/// ConverterParameter: "All", "Right", "TopRight" or "BottomRight".</summary>
public sealed class RadiusPartConverter : IValueConverter
{
    public double Inset { get; set; } = 1;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double r = value is CornerRadius c ? c.TopLeft : 0;
        r = Math.Max(0, r - Inset);
        return (parameter as string) switch
        {
            "Right" => new CornerRadius(0, r, r, 0),
            "TopRight" => new CornerRadius(0, r, 0, 0),
            "BottomRight" => new CornerRadius(0, 0, r, 0),
            "Left" => new CornerRadius(r, 0, 0, r),
            _ => new CornerRadius(r),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
