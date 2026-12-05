using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using FLOMASTER.Services;
using FLOMASTER.ViewModels;
using WinForms = System.Windows.Forms;

namespace FLOMASTER.Dashboard
{
    /// <summary>
    /// Дашборд на WebView2 (HTML вместо OverlayWindow): окно без рамки, шапка/статус-бар — в HTML.
    /// HTML-файлы лежат папкой dashboard\ рядом с exe и отдаются виртуальным хостом flomaster.app
    /// (file:// не использовать). Classic-дашборд остаётся fallback'ом — класс не трогает OverlayWindow.
    /// </summary>
    public partial class DashboardWindow : Window
    {
        private const string HostName = "flomaster.app";

        private readonly MainViewModel _vm;
        private readonly ProcessTracker _tracker;
        private readonly UiController? _ui;
        private DashboardBridge? _bridge; // создаётся при подключении WebView2, Dispose — в Closed
        private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        public DashboardWindow(MainViewModel vm, ProcessTracker tracker, WinForms.Screen? preferred, UiController? ui = null)
        {
            InitializeComponent();
            _vm = vm;
            _tracker = tracker;
            _ui = ui;

            // память монитора — как у классического дашборда
            if (preferred != null && !preferred.Bounds.IsEmpty)
            {
                Left = preferred.WorkingArea.Left + Math.Max(0, (preferred.WorkingArea.Width - Width) / 2);
                Top = preferred.WorkingArea.Top + Math.Max(0, (preferred.WorkingArea.Height - Height) / 2);
            }

            Loaded += async (_, _) => await InitializeWebViewAsync();
            Closed += (_, _) => { _bridge?.Dispose(); _tracker.Dispose(); };
            // таймер трекинга запускает владелец окна: без Start снимок running пустой
            _tracker.Start();
        }

        private async Task InitializeWebViewAsync()
        {
            // Evergreen Runtime: нет — говорим прямо и отсылаем к Classic, без автоскачивания
            try
            {
                var version = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrEmpty(version)) throw new InvalidOperationException("WebView2 Runtime not found");
            }
            catch (Exception ex)
            {
                HostError.Text = "WebView2 Runtime is not installed — HTML dashboard is unavailable.\n" +
                                 "Switch Settings → Dashboard to Classic mode.\n\n" + ex.Message;
                HostError.Visibility = Visibility.Visible;
                Logger.Log("Dashboard", $"WebView2 Runtime missing: {ex.Message}", "warn");
                return;
            }

            try
            {
                await Web.EnsureCoreWebView2Async();
                var core = Web.CoreWebView2;

                // dashboard\ — рядом с exe (single-file бандл её не несёт)
                var dir = Path.Combine(AppContext.BaseDirectory, "dashboard");
                if (!Directory.Exists(dir))
                {
                    HostError.Text = $"Dashboard files not found:\n{dir}";
                    HostError.Visibility = Visibility.Visible;
                    Logger.Log("Dashboard", $"dashboard\\ missing at {dir}", "error");
                    return;
                }
                core.SetVirtualHostNameToFolderMapping(HostName, dir,
                    Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow);

                // мост: window.flomaster в JS (см. dashboard\src\bridge.js)
                _bridge = new DashboardBridge(_vm, _tracker, Post);
                core.AddHostObjectToScript("flomaster", _bridge);

                // оконные команды шапки мимо контракта моста (minimize/close/switch/dragStart)
                core.WebMessageReceived += (_, e) =>
                {
                    try
                    {
                        var msg = JsonSerializer.Deserialize<JsonNode>(e.WebMessageAsJson);
                        if (msg?["window"]?.GetValue<string>() is not string cmd) return;
                        switch (cmd)
                        {
                            case "dragStart":
                                // JS шлёт на mousedown titlebar. DragMove под WebView2 не срабатывает
                                // (захват ввода у браузерного контрола) — отдаём клик заголовку Win32,
                                // системный drag делает сам. Состояние кнопки — тоже Win32: WPF видит
                                // всегда Released, ввод захвачен дочерним Chromium-окном
                                if ((GetAsyncKeyState(VkLButton) & 0x8000) == 0) break;
                                ReleaseCapture();
                                SendMessage(new System.Windows.Interop.WindowInteropHelper(this).Handle,
                                    WmNclButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
                                break;
                            case "resizeStart":
                                // HTML-грип в углу: нативный уголок WebView2 перекрывает — тянем за
                                // HTBOTTOMRIGHT тем же механизмом, что и dragStart
                                if ((GetAsyncKeyState(VkLButton) & 0x8000) == 0) break;
                                ReleaseCapture();
                                SendMessage(new System.Windows.Interop.WindowInteropHelper(this).Handle,
                                    WmNclButtonDown, (IntPtr)HtBottomRight, IntPtr.Zero);
                                break;
                            case "minimize": WindowState = WindowState.Minimized; break;
                            case "close": Close(); break;
                            case "switch": _ui?.SwitchLauncher(); break;
                        }
                    }
                    catch (Exception ex) { Logger.Log("Dashboard", $"window cmd failed: {ex.Message}", "warn"); }
                };

                core.Navigate($"https://{HostName}/index.html");
                Logger.Log("Dashboard", "HTML dashboard started", "info");
            }
            catch (Exception ex)
            {
                HostError.Text = "Failed to start HTML dashboard:\n" + ex.Message;
                HostError.Visibility = Visibility.Visible;
                Logger.Log("Dashboard", $"init failed: {ex.Message}", "error");
            }
        }

        /// <summary>Push C# → JS: плоское { event, …payload } — форму слушает dashboard\src\data.js.</summary>
        private void Post(string ev, object payload)
        {
            try
            {
                if (Web.CoreWebView2 == null) return;
                var node = JsonSerializer.SerializeToNode(payload, Json)!.AsObject();
                node["event"] = ev;
                Web.CoreWebView2.PostWebMessageAsJson(node.ToJsonString());
            }
            catch (Exception ex) { Logger.Log("Dashboard", $"post '{ev}' failed: {ex.Message}", "warn"); }
        }

        // ---- Win32: перетаскивание безрамочного окна (WM_NCLBUTTONDOWN по заголовку) ----
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        private const int VkLButton = 0x01;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        private const int WmNclButtonDown = 0x00A1;
        private const int HtCaption = 2;
        private const int HtBottomRight = 17;
    }
}
