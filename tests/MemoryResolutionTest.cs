using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal static class ResolutionTest
{
    internal static void During(Action open, Action<Window> inspect)
    {
        Exception failure = null;
        var pending = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            var dialog = PresentationSource.CurrentSources.OfType<PresentationSource>()
                .Select(s => s.RootVisual).OfType<Window>().SingleOrDefault(w => w.Title == "Revisar recuerdos");
            if (dialog == null) { failure = new Exception("No se abrió la revisión de recuerdos."); return; }
            try { inspect(dialog); }
            catch (Exception error) { failure = error; }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }));
        try { open(); }
        finally { pending.Abort(); }
        if (failure != null) throw failure;
        if (pending.Status != DispatcherOperationStatus.Completed) throw new Exception("No se abrió la revisión de recuerdos.");
    }

    internal static void Click(Window window, string label)
    {
        var button = Controls(window).OfType<Button>().SingleOrDefault(b => b.IsVisible && Equals(b.Content, label));
        if (button == null || !button.IsEnabled) throw new Exception("No se puede elegir " + label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    internal static void HasText(Window window, string fragment)
    {
        if (!Controls(window).OfType<TextBlock>().Any(x => x.IsVisible && x.Text.Contains(fragment)))
            throw new Exception("Falta en pantalla: " + fragment);
    }

    private static IEnumerable<DependencyObject> Controls(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var node in Controls(child)) yield return node;
    }
}
