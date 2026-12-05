using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FLOMASTER.Services
{
    /// <summary>
    /// Иконки для HTML-дашборда в PNG data URI. Параллель OverlayWindow.ExtractIcon
    /// (классика не тронута): тот же выбор источника — родная .ico (IconPath) либо иконка exe.
    /// Кэш по (путь, mtime): пересборка exe или замена .ico инвалидируют запись сама.
    /// </summary>
    public static class IconService
    {
        private static readonly Dictionary<string, (DateTime Mtime, string DataUri)> _cache = new();
        private const int Size = 48; // контракт моста: icon = PNG data URI 48px

        /// <summary>PNG data URI иконки пресета; не удалось — null (плитка без иконки).</summary>
        public static string? GetPngDataUri(string? exePath, string? iconPath = null)
        {
            var source = !string.IsNullOrEmpty(iconPath) && File.Exists(iconPath) ? iconPath : exePath;
            if (string.IsNullOrEmpty(source) || !File.Exists(source)) return null;

            DateTime mtime;
            try { mtime = File.GetLastWriteTimeUtc(source); } catch { return null; }

            var key = source + "|" + (iconPath ?? "");
            lock (_cache)
            {
                if (_cache.TryGetValue(key, out var hit) && hit.Mtime == mtime) return hit.DataUri;
            }

            var dataUri = Encode(exePath, iconPath);
            if (dataUri == null) return null;

            lock (_cache) _cache[key] = (mtime, dataUri);
            return dataUri;
        }

        private static string? Encode(string? exePath, string? iconPath)
        {
            try
            {
                ImageSource? src = null;
                if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
                {
                    try
                    {
                        using var ico = new System.Drawing.Icon(iconPath, Size, Size);
                        src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                            ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    }
                    catch { /* битая .ico — падаем на иконку exe, как в классике */ }
                }
                if (src == null)
                {
                    if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
                    using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                    if (icon == null) return null;
                    src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                }
                if (src == null) return null;
                src.Freeze();

                // системная иконка приходит 32px — масштабируем до контрактных 48
                var target = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    var scale = Math.Min((double)Size / src.Width, (double)Size / src.Height);
                    dc.PushTransform(new ScaleTransform(scale, scale));
                    dc.DrawImage(src, new Rect(0, 0, src.Width, src.Height));
                    dc.Pop();
                }
                target.Render(visual);

                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(target));
                using var ms = new MemoryStream();
                png.Save(ms);
                return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
            }
            catch { return null; }
        }
    }
}
