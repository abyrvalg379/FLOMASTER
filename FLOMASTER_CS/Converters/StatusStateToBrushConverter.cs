using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using FLOMASTER.Models;

namespace FLOMASTER.Converters
{
    /// <summary>Точка статус-бара: Ready — зелёная, Launching/Scanning — акцентная (оранжевая).</summary>
    public class StatusStateToBrushConverter : IValueConverter
    {
        private static readonly Brush ReadyBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0xBF, 0x5A));
        private static readonly Brush BusyBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x00));

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is LauncherState s && s == LauncherState.Ready ? ReadyBrush : BusyBrush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
