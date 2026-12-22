using System;
using System.Globalization;
using System.Windows.Data;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     Shows the element when the bound value is <see langword="false" /> — the inverse of
///     <see cref="BooleanToVisibilityConverter" />.
/// </summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is false ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is System.Windows.Visibility.Visible ? false : true;
}
