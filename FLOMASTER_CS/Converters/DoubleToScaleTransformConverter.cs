using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace FLOMASTER.Converters
{
    /// <summary>double → ScaleTransform для LayoutTransform (масштаб статус-бара из настроек).</summary>
    public class DoubleToScaleTransformConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var s = value is double d && d > 0 ? d : 1.0;
            return new ScaleTransform(s, s);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
