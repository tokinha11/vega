using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Vega;

internal static class OcrTests
{
    private const string Spanish = "La selección está lista.";

    [STAThread]
    private static int Main()
    {
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var image = SpanishImage();
        var tests = new Action[] {
            () => Equal(Spanish, ScreenSelection.RecognizeAsync(image).GetAwaiter().GetResult()),
            MoveRegionAndCancel,
            () => Equal("Texto corregido.", Review(image, false, (input, accept, cancel) => {
                Equal(Spanish, input.Text);
                Equal(false, input.IsReadOnly);
                input.Text = " ";
                Equal(false, accept.IsEnabled);
                input.Text = "Texto corregido.";
                Equal(true, accept.IsEnabled);
                Click(accept);
            })),
            () => Equal("cción es", Review(image, true, (input, accept, cancel) => {
                Equal(false, accept.IsEnabled);
                input.Select(7, 8);
                Equal(true, accept.IsEnabled);
                Click(accept);
            })),
            () => Equal(null, Review(image, true, (input, accept, cancel) => {
                input.Select(2, 1);
                Equal(false, accept.IsEnabled);
                Click(cancel);
            })),
            () => Equal(null, Review(image, false, (input, accept, cancel) => Click(cancel))),
            () => Equal(null, Review(image, true, (input, accept, cancel) => {
                var dialog = Window.GetWindow(input);
                dialog.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dialog),
                    0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            }))
        };
        var names = new[] { "Recognizes Spanish", "Moves region without capture", "Returns reviewed edit", "Returns arbitrary substring", "Rejects whitespace-only selection", "Cancels without text", "Escape cancels review" };
        int passed = 0;
        for (int i = 0; i < tests.Length; i++)
        {
            try { tests[i](); passed++; Console.WriteLine(names[i] + ": passed"); }
            catch (Exception error) { Console.Error.WriteLine(names[i] + ": " + error); }
        }
        Console.WriteLine("OCR: " + passed + "/" + tests.Length + " passed.");
        return passed == tests.Length ? 0 : 1;
    }

    private static void MoveRegionAndCancel()
    {
        var owner = new Window();
        Exception failure = null;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => {
            var picker = Application.Current.Windows.Cast<Window>().Single(w => w.IsVisible);
            Action<Key> press = key => picker.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(picker), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            try
            {
                var frame = Controls<System.Windows.Shapes.Rectangle>(picker.Content as DependencyObject).Single();
                press(Key.Right);
                Equal(true, frame.IsVisible);
                double left = Canvas.GetLeft(frame);
                press(Key.Left);
                Equal(true, Canvas.GetLeft(frame) < left);
            }
            catch (Exception error) { failure = error; }
            finally { press(Key.Escape); }
        }));
        Equal(null, ScreenSelection.PickAsync(owner, false).GetAwaiter().GetResult());
        owner.Close();
        if (failure != null) throw failure;
    }

    private static BitmapSource SpanishImage()
    {
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, 720, 140));
            context.DrawText(new FormattedText(Spanish, System.Globalization.CultureInfo.GetCultureInfo("es-ES"),
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 54, Brushes.Black, 1.0), new Point(32, 29));
        }
        var bitmap = new RenderTargetBitmap(720, 140, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        bitmap.Freeze();
        return bitmap;
    }

    private static string Review(BitmapSource image, bool selectText, Action<TextBox, Button, Button> interact)
    {
        var owner = new Window();
        new WindowInteropHelper(owner).EnsureHandle();
        Exception failure = null;
        DispatcherOperation interaction = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(() => {
                try
                {
                    Equal(false, owner.IsVisible);
                    var dialog = Application.Current.Windows.Cast<Window>().Single(w => w.IsVisible);
                    Equal(owner, dialog.Owner);
                    var content = (DependencyObject)dialog.Content;
                    Equal(image, Controls<Image>(content).Single().Source);
                    var buttons = Controls<Button>(content).ToArray();
                    interact(Controls<TextBox>(content).Single(), buttons.Single(b => b.IsDefault),
                        buttons.Single(b => b.IsCancel));
                    Equal(false, dialog.IsVisible);
                }
                catch (Exception error)
                {
                    failure = error;
                    foreach (var window in Application.Current.Windows.Cast<Window>().Where(w => w.IsVisible).ToArray())
                        window.Close();
                }
            }));
        string result;
        try { result = ScreenSelection.Review(owner, image, Spanish, selectText); }
        finally { interaction.Abort(); owner.Close(); }
        if (failure != null) throw failure;
        return result;
    }

    private static System.Collections.Generic.IEnumerable<T> Controls<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T) yield return (T)root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var control in Controls<T>(child)) yield return control;
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void Equal(object expected, object actual)
    {
        if (!object.Equals(expected, actual)) throw new Exception("Expected [" + expected + "], got [" + actual + "].");
    }
}
