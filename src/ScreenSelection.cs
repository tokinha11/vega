using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using AsyncStatus = Windows.Foundation.AsyncStatus;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;

namespace Vega
{
    internal static class ScreenSelection
    {
        public static async Task<string> PickAsync(Window owner, bool selectText)
        {
            if (owner == null || !owner.Dispatcher.CheckAccess())
                throw new InvalidOperationException("La selección debe iniciarse desde la ventana de Vega.");

            bool restoreOwner = owner.IsVisible;
            bool ownerClosed = false;
            EventHandler closed = delegate { ownerClosed = true; };
            owner.Closed += closed;
            string failure = "No se pudo seleccionar la región de la pantalla.";
            try
            {
                if (restoreOwner) owner.Hide();
                var selector = new RegionSelector();
                bool? confirmed = selector.ShowDialog();
                if (selector.Failed) throw new InvalidOperationException();
                if (confirmed != true || ownerClosed) return null;

                failure = "No se pudo capturar la región seleccionada.";
                // The dialog has closed. Also hide Vega if it was invoked again while drawing.
                if (owner.IsVisible) owner.Hide();
                if (DwmFlush() != 0) throw new InvalidOperationException();
                BitmapSource preview = Capture(selector.Region);

                failure = "No se pudo reconocer el texto con el OCR local de Windows. Comprueba los idiomas de OCR instalados.";
                string recognized = await RecognizeAsync(preview);
                if (ownerClosed) return null;

                failure = "No se pudo mostrar la revisión del texto seleccionado.";
                return Review(restoreOwner ? owner : null, preview, recognized, selectText);
            }
            catch (Exception error)
            {
                throw new InvalidOperationException(failure, error);
            }
            finally
            {
                owner.Closed -= closed;
                if (restoreOwner && !ownerClosed)
                {
                    try
                    {
                        if (!owner.IsVisible) owner.Show();
                        owner.Activate();
                    }
                    catch (InvalidOperationException error)
                    {
                        throw new InvalidOperationException("No se pudo restaurar la ventana de Vega.", error);
                    }
                }
            }
        }

        internal static async Task<string> RecognizeAsync(BitmapSource source)
        {
            var spanish = new Language("es-ES");
            var engine = OcrEngine.IsLanguageSupported(spanish) ? OcrEngine.TryCreateFromLanguage(spanish) :
                OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) throw new InvalidOperationException("No hay un idioma de OCR instalado en Windows.");

            double scale = (double)OcrEngine.MaxImageDimension / Math.Max(source.PixelWidth, source.PixelHeight);
            if (scale < 1)
            {
                source = new TransformedBitmap(source, new ScaleTransform(
                    Math.Max(scale, 1.0 / source.PixelWidth), Math.Max(scale, 1.0 / source.PixelHeight)));
            }
            if (source.Format != PixelFormats.Bgr32)
                source = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
            int stride = checked(source.PixelWidth * 4);
            var pixels = new byte[checked(stride * source.PixelHeight)];
            source.CopyPixels(pixels, stride, 0);
            using (var writer = new DataWriter())
            {
                writer.WriteBytes(pixels);
                using (var bitmap = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), BitmapPixelFormat.Bgra8,
                    source.PixelWidth, source.PixelHeight, BitmapAlphaMode.Ignore))
                {
                    var recognized = new TaskCompletionSource<OcrResult>();
                    var operation = engine.RecognizeAsync(bitmap);
                    try
                    {
                        operation.Completed = (finished, status) => {
                            try
                            {
                                if (status == AsyncStatus.Canceled) recognized.TrySetCanceled();
                                else recognized.TrySetResult(finished.GetResults());
                            }
                            catch (Exception error) { recognized.TrySetException(error); }
                        };
                        var result = await recognized.Task.ConfigureAwait(false);
                        return string.Join(Environment.NewLine, result.Lines.Select(line => line.Text));
                    }
                    finally { operation.Close(); }
                }
            }
        }

        internal static string Review(Window owner, BitmapSource preview, string recognized, bool selectText)
        {
            var dialog = new Window {
                Title = selectText ? "Seleccionar texto · Vega" : "Revisar región · Vega",
                Owner = owner,
                WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false, Topmost = true, Width = 580, Height = 470, MinWidth = 340, MinHeight = 370
            };
            var body = new DockPanel { Margin = new Thickness(18), LastChildFill = true };
            dialog.Content = body;
            var image = new Image { Source = preview, MaxHeight = 160, Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 0, 12) };
            AutomationProperties.SetName(image, "Vista previa de la región seleccionada");
            DockPanel.SetDock(image, Dock.Top);
            body.Children.Add(image);

            var hint = new TextBlock { Text = selectText ? "Selecciona con el ratón o el teclado el fragmento que quieres usar." :
                "Revisa y corrige el texto que quieres usar.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(hint, Dock.Top);
            body.Children.Add(hint);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(actions, Dock.Bottom);
            body.Children.Add(actions);
            var cancel = new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(12, 5, 12, 5) };
            var accept = new Button { Content = selectText ? "Usar fragmento" : "Usar texto", IsDefault = true,
                Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0) };
            actions.Children.Add(cancel);
            actions.Children.Add(accept);

            var input = new TextBox { Text = recognized, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AllowDrop = false };
            AutomationProperties.SetName(input, "Texto reconocido");
            input.CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste,
                (sender, e) => { e.Handled = true; }, (sender, e) => { e.CanExecute = false; e.Handled = true; }));
            body.Children.Add(input);

            Func<string> chosen = () => selectText ? input.SelectedText : input.Text;
            Func<string, bool> canUse = value => !string.IsNullOrWhiteSpace(value);
            Action update = () => accept.IsEnabled = canUse(chosen());
            input.TextChanged += (sender, e) => update();
            input.SelectionChanged += (sender, e) => update();
            update();
            string text = null;
            accept.Click += delegate {
                string value = chosen();
                if (!canUse(value)) return;
                text = value;
                dialog.DialogResult = true;
            };
            cancel.Click += delegate { dialog.DialogResult = false; };
            dialog.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                dialog.DialogResult = false;
            };
            dialog.Loaded += delegate { input.Focus(); };
            return dialog.ShowDialog() == true ? text : null;
        }

        private static BitmapSource Capture(Drawing.Rectangle region)
        {
            using (var bitmap = new Drawing.Bitmap(region.Width, region.Height, Imaging.PixelFormat.Format32bppRgb))
            {
                using (var graphics = Drawing.Graphics.FromImage(bitmap))
                {
                    IntPtr destination = graphics.GetHdc();
                    try
                    {
                        IntPtr screen = GetDC(IntPtr.Zero);
                        if (screen == IntPtr.Zero) throw new InvalidOperationException();
                        try
                        {
                            const uint SourceCopyWithLayeredWindows = 0x00CC0020 | 0x40000000;
                            if (!BitBlt(destination, 0, 0, region.Width, region.Height, screen,
                                region.X, region.Y, SourceCopyWithLayeredWindows)) throw new InvalidOperationException();
                        }
                        finally { ReleaseDC(IntPtr.Zero, screen); }
                    }
                    finally { graphics.ReleaseHdc(destination); }
                }
                var data = bitmap.LockBits(new Drawing.Rectangle(0, 0, region.Width, region.Height),
                    Imaging.ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try
                {
                    var source = BitmapSource.Create(region.Width, region.Height, 96, 96, PixelFormats.Bgr32,
                        null, data.Scan0, checked(data.Stride * region.Height), data.Stride);
                    source.Freeze();
                    return source;
                }
                finally { bitmap.UnlockBits(data); }
            }
        }

        private sealed class RegionSelector : Window
        {
            private readonly Drawing.Rectangle desktop;
            private readonly Canvas surface;
            private readonly Rectangle outline;
            private Drawing.Point start;
            private bool drawing;

            public Drawing.Rectangle Region { get; private set; }
            public bool Failed { get; private set; }

            public RegionSelector()
            {
                // Keep selection and capture in the same native screen coordinate space, including negative origins.
                desktop = new Drawing.Rectangle(GetSystemMetrics(76), GetSystemMetrics(77),
                    GetSystemMetrics(78), GetSystemMetrics(79));
                Title = "Seleccionar región · Vega";
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                AllowsTransparency = true;
                Background = Brushes.Transparent;
                ShowInTaskbar = false;
                Topmost = true;
                Cursor = Cursors.Cross;
                Left = SystemParameters.VirtualScreenLeft;
                Top = SystemParameters.VirtualScreenTop;
                Width = SystemParameters.VirtualScreenWidth;
                Height = SystemParameters.VirtualScreenHeight;

                surface = new Canvas { Background = new SolidColorBrush(Color.FromArgb(46, 0, 0, 0)) };
                Content = surface;
                outline = new Rectangle { Stroke = Brushes.LightCyan, StrokeThickness = 2,
                    Visibility = Visibility.Collapsed, IsHitTestVisible = false };
                surface.Children.Add(outline);
                var hint = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 8, 12, 8), IsHitTestVisible = false,
                    Child = new TextBlock { Text = "Arrastra o usa las flechas · Mayús + flechas: tamaño\nIntro: revisar · Esc: cancelar",
                        Foreground = Brushes.White, FontSize = 15 } };
                surface.Children.Add(hint);
                Loaded += delegate {
                    const uint NoZOrderOrActivation = 0x0004 | 0x0010;
                    if (!SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero,
                        desktop.Left, desktop.Top, desktop.Width, desktop.Height, NoZOrderOrActivation))
                    {
                        Fail();
                        return;
                    }
                    Point topLeft = surface.PointFromScreen(new Point(0, 0));
                    Canvas.SetLeft(hint, Math.Max(0, topLeft.X) + 18);
                    Canvas.SetTop(hint, Math.Max(0, topLeft.Y) + 18);
                };
                PreviewKeyDown += SelectWithKeyboard;
                surface.MouseLeftButtonDown += Start;
                surface.MouseMove += Draw;
                surface.MouseLeftButtonUp += Finish;
                surface.LostMouseCapture += delegate { drawing = false; outline.Visibility = Visibility.Collapsed; };
            }

            private void SelectWithKeyboard(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { e.Handled = true; DialogResult = false; return; }
                if (drawing) return;
                if (e.Key == Key.Enter && !Region.IsEmpty)
                {
                    e.Handled = true;
                    DialogResult = true;
                    return;
                }
                int dx = e.Key == Key.Left ? -8 : e.Key == Key.Right ? 8 : 0;
                int dy = e.Key == Key.Up ? -8 : e.Key == Key.Down ? 8 : 0;
                if (dx == 0 && dy == 0) return;
                e.Handled = true;
                var box = Region;
                if (box.IsEmpty)
                {
                    int width = GetSystemMetrics(0), height = GetSystemMetrics(1);
                    box = new Drawing.Rectangle(width / 4, height / 3, width / 2, height / 3);
                }
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    box.Width = Math.Max(2, Math.Min(desktop.Right - box.Left, box.Width + dx));
                    box.Height = Math.Max(2, Math.Min(desktop.Bottom - box.Top, box.Height + dy));
                }
                else
                {
                    box.X = Math.Max(desktop.Left, Math.Min(desktop.Right - box.Width, box.X + dx));
                    box.Y = Math.Max(desktop.Top, Math.Min(desktop.Bottom - box.Height, box.Y + dy));
                }
                Region = box;
                ShowFrame(box.Location, new Drawing.Point(box.Right, box.Bottom));
            }

            private void Start(object sender, MouseButtonEventArgs e)
            {
                if (drawing) return;
                Region = Drawing.Rectangle.Empty;
                outline.Visibility = Visibility.Collapsed;
                start = ScreenPoint(e);
                drawing = surface.CaptureMouse();
            }

            private void Draw(object sender, MouseEventArgs e)
            {
                if (!drawing) return;
                ShowFrame(start, ScreenPoint(e));
            }

            private void ShowFrame(Drawing.Point from, Drawing.Point end)
            {
                Point a = surface.PointFromScreen(new Point(from.X, from.Y));
                Point b = surface.PointFromScreen(new Point(end.X, end.Y));
                Canvas.SetLeft(outline, Math.Min(a.X, b.X));
                Canvas.SetTop(outline, Math.Min(a.Y, b.Y));
                outline.Width = Math.Abs(a.X - b.X);
                outline.Height = Math.Abs(a.Y - b.Y);
                outline.Visibility = Visibility.Visible;
            }

            private void Finish(object sender, MouseButtonEventArgs e)
            {
                if (!drawing) return;
                Drawing.Point end = ScreenPoint(e);
                surface.ReleaseMouseCapture();
                if (start.X == end.X || start.Y == end.Y) return;
                Region = Drawing.Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
                    Math.Max(start.X, end.X) + 1, Math.Max(start.Y, end.Y) + 1);
                DialogResult = true;
            }

            private Drawing.Point ScreenPoint(MouseEventArgs e)
            {
                Point point = surface.PointToScreen(e.GetPosition(surface));
                return new Drawing.Point(
                    Math.Max(desktop.Left, Math.Min(desktop.Right - 1, (int)Math.Round(point.X))),
                    Math.Max(desktop.Top, Math.Min(desktop.Bottom - 1, (int)Math.Round(point.Y))));
            }

            private void Fail()
            {
                Failed = true;
                DialogResult = false;
            }
        }

        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after,
            int x, int y, int width, int height, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height,
            IntPtr source, int sourceX, int sourceY, uint operation);
    }
}
