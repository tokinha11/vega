using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Xml;
using Forms = System.Windows.Forms;
using Point = System.Windows.Point;

namespace Vega
{
    internal static class Program
    {
        const int HotkeyId = 1, WmHotkey = 0x0312;
        const uint CtrlShiftNoRepeat = 0x0002 | 0x0004 | 0x4000;

        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);

        static Icon VegaIcon()
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.MidnightBlue, 1, 1, 30, 30);
                g.FillPolygon(Brushes.PaleTurquoise, new[] {
                    new PointF(16, 1), new PointF(20, 12), new PointF(31, 16), new PointF(20, 20),
                    new PointF(16, 31), new PointF(12, 20), new PointF(1, 16), new PointF(12, 12)
                });
                IntPtr handle = bitmap.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        private static EmbeddedSearch embedded;

        private static void ConfigureEmbedded(string model)
        {
            if (model == SemanticSearch.EmbeddedModel)
            {
                if (embedded != null) return;
                try { embedded = new EmbeddedSearch(MemoryStore.ForCurrentUser(), HistoryStore.ForCurrentUser()); }
                catch (Exception error) { if (!MemoryStore.IsStorageError(error)) throw; return; }
                SemanticSearch.EmbeddedLookup = embedded.FindAsync;
            }
            else if (embedded != null)
            {
                SemanticSearch.EmbeddedLookup = null;
                embedded.Dispose();
                embedded = null;
            }
        }

        internal static void ApplySearchSettings(SearchWindow search, ChatSettings previous, ChatSettings saved)
        {
            if (previous.EmbeddingModel != saved.EmbeddingModel && search != null &&
                (previous.EmbeddingModel == SemanticSearch.EmbeddedModel || saved.EmbeddingModel == SemanticSearch.EmbeddedModel))
                search.Close();
            ConfigureEmbedded(saved.EmbeddingModel);
        }

        [STAThread]
        static void Main()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try { ConfigureEmbedded(SettingsStore.ForCurrentUser().Load().EmbeddingModel); }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException || error is XmlException)) throw;
                // The normal settings reader reports the error when settings are needed.
            }
            var overlay = new Overlay();
            var handle = new WindowInteropHelper(overlay).EnsureHandle();
            var source = HwndSource.FromHwnd(handle);
            HistoryWindow history = null;
            // Startup and the tray menu use the primary notification area.
            Action invoke = delegate {
                if (history != null) history.Close();
                var work = SystemParameters.WorkArea;
                overlay.InvokeFrom(new Point(work.Right - 110, work.Bottom + 18));
            };
            source.AddHook(delegate(IntPtr window, int message, IntPtr id, IntPtr data, ref bool handled) {
                if (message == WmHotkey && id.ToInt32() == HotkeyId)
                {
                    if (history != null) history.Close();
                    var work = SystemParameters.WorkArea;
                    overlay.InvokeFromHotkey(new Point(work.Right - 110, work.Bottom + 18));
                    handled = true;
                }
                return IntPtr.Zero;
            });
            using (var icon = VegaIcon())
            using (var menu = new Forms.ContextMenuStrip())
            using (var tray = new Forms.NotifyIcon { Icon = icon, Text = "Vega", ContextMenuStrip = menu })
            {
                SettingsWindow settings = null;
                MemoriesWindow memories = null;
                SearchWindow search = null;
                menu.Items.Add("Invocar a Vega", null, delegate { invoke(); });
                menu.Items.Add("Nueva conversación", null, delegate { overlay.NewConversation(); });
                menu.Items.Add("Historial…", null, delegate {
                    if (history == null)
                    {
                        history = new HistoryWindow(overlay);
                        history.Closed += delegate { history = null; };
                        history.Show();
                    }
                    else history.RefreshThreads();
                    if (history.WindowState == WindowState.Minimized) history.WindowState = WindowState.Normal;
                    history.Activate();
                });
                menu.Items.Add("Recuerdos…", null, delegate {
                    if (memories == null)
                    {
                        try { memories = new MemoriesWindow(MemoryStore.ForCurrentUser()); }
                        catch (Exception error)
                        {
                            if (!MemoryStore.IsStorageError(error)) throw;
                            MessageBox.Show("No se pudo acceder a los recuerdos de Vega.", "Recuerdos de Vega");
                            return;
                        }
                        memories.Closed += delegate { memories = null; };
                        memories.Show();
                    }
                    else memories.RefreshMemories();
                    if (memories.WindowState == WindowState.Minimized) memories.WindowState = WindowState.Normal;
                    memories.Activate();
                });
                menu.Items.Add("Buscar en memoria…", null, delegate {
                    if (search == null)
                    {
                        search = new SearchWindow();
                        search.Closed += delegate { search = null; };
                        search.Show();
                    }
                    if (search.WindowState == WindowState.Minimized) search.WindowState = WindowState.Normal;
                    search.Activate();
                });
                menu.Items.Add("Configuración…", null, delegate {
                    if (history != null) history.Close();
                    overlay.Dismiss();
                    if (settings == null)
                    {
                        settings = SettingsWindow.CreateForCurrentUser();
                        if (settings == null) return;
                        settings.Saved += delegate(ChatSettings previous, ChatSettings saved) {
                            ApplySearchSettings(search, previous, saved);
                            overlay.SettingsSaved(previous, saved);
                        };
                        settings.Closed += delegate { settings = null; };
                        settings.Show();
                    }
                    if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
                    settings.Activate();
                });
                menu.Items.Add("Salir de Vega", null, delegate { overlay.Dismiss(); app.Shutdown(); });
                tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) {
                    if (e.Button != Forms.MouseButtons.Left) return;
                    if (history != null) history.Close();
                    var cursor = Forms.Cursor.Position;
                    overlay.InvokeFrom(source.CompositionTarget.TransformFromDevice.Transform(new Point(cursor.X, cursor.Y)));
                };
                tray.Visible = true;
                bool registered = RegisterHotKey(handle, HotkeyId, CtrlShiftNoRepeat, (uint)Forms.Keys.Space);
                if (registered) tray.Text = "Vega · Ctrl + Mayús + Espacio";
                else tray.ShowBalloonTip(4000, "Vega", "Atajo no disponible. Usa el icono de la bandeja.", Forms.ToolTipIcon.Info);
                app.Exit += delegate {
                    ConfigureEmbedded(null);
                    if (registered) UnregisterHotKey(handle, HotkeyId);
                };
                invoke();
                app.Run();
            }
        }
    }
}
