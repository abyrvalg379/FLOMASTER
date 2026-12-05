using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FLOMASTER.Controls
{
    /// <summary>
    /// Заголовок-аккордеон компакт-режима: клик по всей строке тогглит секцию.
    /// Title — имя секции, Subtitle — контекст (например корень проекта), Count — счётчик
    /// (пустая секция: IsEmpty — серый заголовок без счётчика, клик раскрывает empty-state).
    /// </summary>
    public partial class AccordionHeader : UserControl
    {
        public event RoutedEventHandler? Click;

        public AccordionHeader()
        {
            InitializeComponent();
            UpdateVisual();
        }

        public static readonly DependencyProperty TitleProperty =
            DependencyProperty.Register(nameof(Title), typeof(string), typeof(AccordionHeader),
                new PropertyMetadata("", (d, _) => ((AccordionHeader)d).UpdateVisual()));
        public static readonly DependencyProperty SubtitleProperty =
            DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(AccordionHeader),
                new PropertyMetadata("", (d, _) => ((AccordionHeader)d).UpdateVisual()));
        public static readonly DependencyProperty CountProperty =
            DependencyProperty.Register(nameof(Count), typeof(int), typeof(AccordionHeader),
                new PropertyMetadata(0, (d, _) => ((AccordionHeader)d).UpdateVisual()));
        public static readonly DependencyProperty IsExpandedProperty =
            DependencyProperty.Register(nameof(IsExpanded), typeof(bool), typeof(AccordionHeader),
                new PropertyMetadata(false, (d, _) => ((AccordionHeader)d).UpdateVisual()));
        public static readonly DependencyProperty IsEmptyProperty =
            DependencyProperty.Register(nameof(IsEmpty), typeof(bool), typeof(AccordionHeader),
                new PropertyMetadata(false, (d, _) => ((AccordionHeader)d).UpdateVisual()));

        public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
        public string Subtitle { get => (string)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
        public int Count { get => (int)GetValue(CountProperty); set => SetValue(CountProperty, value); }
        public bool IsExpanded { get => (bool)GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
        public bool IsEmpty { get => (bool)GetValue(IsEmptyProperty); set => SetValue(IsEmptyProperty, value); }

        private void UpdateVisual()
        {
            TitleText.Text = Title;
            SubText.Text = string.IsNullOrEmpty(Subtitle) ? "" : "· " + Subtitle;
            SubText.Visibility = string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
            // пустая секция — серый заголовок без счётчика
            CountText.Text = IsEmpty ? "" : $"· {Count}";
            CountText.Visibility = IsEmpty ? Visibility.Collapsed : Visibility.Visible;
            Chevron.Text = IsExpanded ? "" : ""; // ▾ / ▸ (MDL2)

            var dim = (Brush)FindResource("DimBrush");
            var text = (Brush)FindResource("TextBrush");
            TitleText.Foreground = IsEmpty ? dim : text;
            Marker.Opacity = IsEmpty ? 0.4 : 1;
        }

        private void RootButton_Click(object sender, RoutedEventArgs e) => Click?.Invoke(this, e);
    }
}
