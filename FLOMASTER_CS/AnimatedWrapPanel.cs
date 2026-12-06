using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FLOMASTER
{
    /// <summary>
    /// WrapPanel с плавной перестановкой: дети arrange-ятся сразу в целевые слоты, а «приезжают»
    /// туда анимацией TranslateTransform от старого слота (RenderTransform не влияет на layout —
    /// костыль с повторным Arrange не нужен). Новые дети ложатся мгновенно. Ритм анимации —
    /// общий язык проекта: ease-out ~200 мс, как шторки и дашборд.
    /// </summary>
    public class AnimatedWrapPanel : Panel
    {
        private static readonly Duration Duration = new(TimeSpan.FromMilliseconds(220));
        private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        /// <summary>Пауза скольжения (тяга окна за край/шапку): слоты занимаются мгновенно —
        /// контент следует за рамкой, без «догоняющего» 220мс-перезапуска каждый кадр
        /// (это и давало render-lag «контент со старой шириной» при ресайзе).</summary>
        public static bool PauseAnimations { get; set; }

        private readonly Dictionary<UIElement, Point> _slots = new();
        private readonly Dictionary<UIElement, Point> _oldSlots = new();

        protected override Size MeasureOverride(Size availableSize)
        {
            var width = double.IsInfinity(availableSize.Width) ? double.MaxValue : availableSize.Width;
            double x = 0, y = 0, rowHeight = 0;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(width, double.PositiveInfinity));
                var size = child.DesiredSize;
                if (x > 0 && x + size.Width > width)
                {
                    x = 0;
                    y += rowHeight;
                    rowHeight = 0;
                }
                _slots[child] = new Point(x, y);
                x += size.Width;
                rowHeight = Math.Max(rowHeight, size.Height);
            }
            return new Size(Math.Min(width, double.MaxValue), y + rowHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (UIElement child in InternalChildren)
            {
                if (!_slots.TryGetValue(child, out var slot)) continue;
                child.Arrange(new Rect(slot, child.DesiredSize));

                if (child.RenderTransform is not TranslateTransform tt)
                {
                    tt = new TranslateTransform();
                    child.RenderTransform = tt;
                }
                if (_oldSlots.TryGetValue(child, out var old) && !PauseAnimations)
                {
                    // старт: визуально остаёмся в старом слоте, скользим в новый
                    var animX = new DoubleAnimation(old.X - slot.X, 0, Duration) { EasingFunction = Ease };
                    var animY = new DoubleAnimation(old.Y - slot.Y, 0, Duration) { EasingFunction = Ease };
                    tt.BeginAnimation(TranslateTransform.XProperty, animX);
                    tt.BeginAnimation(TranslateTransform.YProperty, animY);
                }
                else
                {
                    tt.BeginAnimation(TranslateTransform.XProperty, null);
                    tt.BeginAnimation(TranslateTransform.YProperty, null);
                    tt.SetValue(TranslateTransform.XProperty, 0.0);
                    tt.SetValue(TranslateTransform.YProperty, 0.0);
                }
            }
            _oldSlots.Clear();
            foreach (var kv in _slots) _oldSlots[kv.Key] = kv.Value;
            _slots.Clear();
            return finalSize;
        }
    }
}
