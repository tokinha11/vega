using System;
using System.Collections.Generic;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Vega;

internal static class OverlayTests
{
    [STAThread]
    private static int Main()
    {
        var tests = new Action[] { StreamAndDismiss, StopAndReplace, SpeakAndReplay, BlankModel, SettingsError,
            ProviderError, StreamingControlsFit, CompletedControlsFit };
        int passed = 0;
        foreach (Action test in tests)
        {
            try { test(); passed++; Console.WriteLine(test.Method.Name + ": passed"); }
            catch (Exception error) { Console.Error.WriteLine(test.Method.Name + ": " + error.Message); }
        }
        Console.WriteLine("Overlay: " + passed + "/" + tests.Length + " passed.");
        return passed == tests.Length ? 0 : 1;
    }

    private static void StreamAndDismiss()
    {
        WithOverlay(w =>
        {
            Submit(w, "  ¿Y mañana?  ");
            Equal("Ollama", LocalChat.Provider);
            Equal("local:small", LocalChat.Model);
            Equal("Eres Nova.\nEstilo de respuesta: Breve", LocalChat.System);
            Equal("¿Y mañana?", LocalChat.Question);
            ThreadPool.QueueUserWorkItem(delegate { LocalChat.Delta("¡Hola"); });
            Wait(() => VisibleText(w, "¡Hola"));
            Equal(false, LocalChat.Completion.Task.IsCompleted);
            Equal(false, Controls(w).OfType<Button>().Any(b => b.IsVisible &&
                AutomationProperties.GetName(b) == "Reproducir de nuevo"));
            LocalChat.Delta(", mañana!\n");
            Wait(() => VisibleText(w, "¡Hola, mañana!\n"));
            LocalChat.Delta(new string('\n', 100) + "final visible");
            var viewer = Controls(w).OfType<ScrollViewer>().Single(v => v.IsVisible &&
                v.VerticalScrollBarVisibility == ScrollBarVisibility.Auto);
            Wait(() => viewer.ScrollableHeight > 0 && viewer.VerticalOffset == viewer.ScrollableHeight);
            viewer.ScrollToTop();
            Wait(() => viewer.VerticalOffset == 0);
            LocalChat.Delta(" con más texto");
            Drain();
            Equal(0d, viewer.VerticalOffset);

            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Equal(false, w.IsVisible);
            Equal(true, LocalChat.Token.IsCancellationRequested);
            LocalChat.Delta("texto atrasado");
            LocalChat.Completion.SetException(new InvalidOperationException("Error atrasado"));
            w.InvokeFrom(new Point(0, 0));
            Drain();
            Equal(false, VisibleText(w, "texto atrasado"));
            Equal(false, VisibleText(w, "Error atrasado"));
            Equal(true, VisibleText(w, "LISTA PARA RESPONDER"));
        });
    }

    private static void StopAndReplace()
    {
        WithOverlay(w =>
        {
            Submit(w, "primera");
            Equal("primera", LocalChat.Question);
            var earlier = LocalChat.Token;
            var earlierDelta = LocalChat.Delta;
            var earlierCompletion = LocalChat.Completion;
            earlierDelta("respuesta parcial");
            Wait(() => VisibleText(w, "respuesta parcial"));
            FindButton(w, "Detener").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(true, earlier.IsCancellationRequested);
            Equal(true, VisibleText(w, "RESPUESTA DETENIDA"));
            Equal(true, VisibleText(w, "respuesta parcial"));

            SettingsStore.Current.Provider = ChatProvider.Magnitude;
            SettingsStore.Current.ModelId = "other:installed";
            Submit(w, "segunda");
            Equal("Magnitude", LocalChat.Provider);
            Equal("other:installed", LocalChat.Model);
            earlierDelta("respuesta anterior");
            earlierCompletion.SetCanceled();
            LocalChat.Delta("respuesta nueva");
            Wait(() => VisibleText(w, "respuesta nueva"));
            Equal(false, VisibleText(w, "respuesta parcial"));
            Equal(false, VisibleText(w, "respuesta anterior"));
            Equal(false, LocalChat.Token.IsCancellationRequested);

            var second = LocalChat.Token;
            var secondCompletion = LocalChat.Completion;
            var input = Controls(w).OfType<TextBox>().Single();
            input.Text = "tercera";
            input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Enter)
                { RoutedEvent = Keyboard.KeyDownEvent });
            Equal(true, second.IsCancellationRequested);
            Equal("tercera", LocalChat.Question);
            secondCompletion.SetCanceled();
        });
    }

    private static void SpeakAndReplay()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            Equal("pregunta", LocalChat.Question);
            LocalChat.Delta("Respuesta ");
            LocalChat.Delta("completa.");
            LocalChat.Completion.SetResult(true);
            Wait(() => SpeechSynthesizer.Spoken == "Respuesta completa.");
            Equal(true, VisibleText(w, "Respuesta completa."));
            var first = SpeechSynthesizer.Last;
            first.Complete();
            Wait(() => VisibleText(w, "RESPUESTA DISPONIBLE"));
            FindButton(w, "Reproducir de nuevo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("Respuesta completa.", SpeechSynthesizer.Spoken);
            Equal(false, ReferenceEquals(first, SpeechSynthesizer.Last));
        });
    }

    private static void BlankModel()
    {
        WithOverlay(w =>
        {
            SettingsStore.Current.ModelId = "";
            Submit(w, "pregunta");
            Wait(() => VisibleText(w, "Elige un modelo local en «Configuración…» desde el menú del icono de Vega en la bandeja."));
            Equal(null, LocalChat.Question);
            Equal("", SettingsStore.Current.ModelId);
        });
    }

    private static void SettingsError()
    {
        WithOverlay(w =>
        {
            SettingsStore.Error = new System.Xml.XmlException();
            Submit(w, "pregunta");
            Wait(() => VisibleText(w, "No se pudo leer la configuración. Revisa el archivo de configuración y vuelve a intentarlo."));
            Equal(null, LocalChat.Question);
        });
    }

    private static void ProviderError()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            Equal("pregunta", LocalChat.Question);
            LocalChat.Delta("parte real");
            LocalChat.Completion.SetException(new InvalidOperationException("Error del motor local."));
            Wait(() => VisibleText(w, "Error del motor local."));
            Equal(true, VisibleText(w, "parte real"));
            Equal(false, Controls(w).OfType<Button>().Any(b => b.IsVisible &&
                AutomationProperties.GetName(b) == "Reproducir de nuevo"));
        });
    }

    private static void StreamingControlsFit()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            AssertControlsFit(w, "Detener");
        });
    }

    private static void CompletedControlsFit()
    {
        WithOverlay(w =>
        {
            Submit(w, "pregunta");
            LocalChat.Delta("Respuesta para comprobar la geometría.");
            LocalChat.Completion.SetResult(true);
            Wait(() => SpeechSynthesizer.Spoken == "Respuesta para comprobar la geometría.");
            AssertControlsFit(w, "Reproducir de nuevo", "Detener");
            SpeechSynthesizer.Last.Complete();
            Wait(() => VisibleText(w, "RESPUESTA DISPONIBLE"));
            AssertControlsFit(w, "Reproducir de nuevo", "Enviar pregunta");
        });
    }

    private static void AssertControlsFit(Overlay window, params string[] buttonNames)
    {
        Drain();
        var rendered = new Rect(window.RenderSize);
        var controls = buttonNames.Select(name => (FrameworkElement)FindButton(window, name))
            .Concat(Controls(window).OfType<TextBox>());
        var clipped = new List<string>();
        foreach (var control in controls)
        {
            var bounds = control.TransformToAncestor(window).TransformBounds(new Rect(control.RenderSize));
            if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0 || !rendered.Contains(bounds))
                clipped.Add(AutomationProperties.GetName(control) + ": " + bounds);
        }
        if (clipped.Count != 0)
            throw new Exception("Controls outside window " + rendered + ": " + string.Join("; ", clipped));
    }

    private static void WithOverlay(Action<Overlay> test)
    {
        LocalChat.Question = null;
        LocalChat.Completion = null;
        SettingsStore.Error = null;
        SettingsStore.Current = new ChatSettings {
            ModelId = "local:small", Provider = ChatProvider.Ollama, SystemPrompt = "Eres Nova.\nEstilo de respuesta: Breve"
        };
        var w = new Overlay();
        try { w.InvokeFrom(new Point(0, 0)); test(w); }
        finally
        {
            w.Dismiss();
            if (LocalChat.Completion != null) LocalChat.Completion.TrySetCanceled();
            Drain();
        }
    }

    private static void Submit(Overlay w, string text)
    {
        Controls(w).OfType<TextBox>().Single().Text = text;
        FindButton(w, "Enviar pregunta").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Drain();
    }

    private static Button FindButton(Overlay w, string name)
    {
        return Controls(w).OfType<Button>().Single(b => b.IsVisible && AutomationProperties.GetName(b) == name);
    }

    private static bool VisibleText(Overlay w, string expected)
    {
        return Controls(w).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == expected);
    }

    private static IEnumerable<DependencyObject> Controls(DependencyObject root)
    {
        yield return root;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            var element = child as DependencyObject;
            if (element != null)
                foreach (var descendant in Controls(element)) yield return descendant;
        }
    }

    private static void Wait(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && watch.ElapsedMilliseconds < 1000)
        {
            Drain();
            Thread.Sleep(1);
        }
        if (!condition()) throw new Exception("Expected visible overlay output");
    }

    private static void Drain()
    {
        Dispatcher.CurrentDispatcher.Invoke(new Action(delegate { }), DispatcherPriority.ApplicationIdle);
    }

    private static void Equal(object expected, object actual)
    {
        if (!object.Equals(expected, actual))
            throw new Exception("Expected <" + expected + ">; got <" + actual + ">");
    }
}

// Link-time doubles run the real WPF window without user settings, inference, or audio.
namespace Vega
{
    internal enum ChatProvider { Magnitude, Ollama }

    internal sealed class ChatSettings
    {
        public ChatProvider Provider;
        public string ModelId, SystemPrompt;
    }

    internal sealed class SettingsStore
    {
        public static ChatSettings Current;
        public static Exception Error;
        public static SettingsStore ForCurrentUser() { return new SettingsStore(); }
        public ChatSettings Load()
        {
            if (Error != null) throw Error;
            return Current;
        }
    }

    internal sealed class LocalChat
    {
        public static string Provider, Model, System, Question;
        public static Action<string> Delta;
        public static CancellationToken Token;
        public static TaskCompletionSource<bool> Completion;

        public Task StreamAsync(string provider, string model, string systemMessage, string question,
            Action<string> onDelta, CancellationToken token)
        {
            Provider = provider; Model = model; System = systemMessage; Question = question;
            Delta = onDelta; Token = token;
            Completion = new TaskCompletionSource<bool>();
            return Completion.Task;
        }
    }
}

namespace System.Speech.Synthesis
{
    internal sealed class SpeechSynthesizer : IDisposable
    {
        public static SpeechSynthesizer Last;
        public static string Spoken;
        public event EventHandler<SpeakCompletedEventArgs> SpeakCompleted;

        public Voice[] GetInstalledVoices() { return new[] { new Voice() }; }
        public void SelectVoice(string name) { }
        public void SpeakAsync(string text) { Last = this; Spoken = text; }
        public void Complete() { SpeakCompleted(this, new SpeakCompletedEventArgs()); }
        public void Dispose() { }
    }

    internal sealed class Voice
    {
        public bool Enabled { get { return true; } }
        public Voice VoiceInfo { get { return this; } }
        public string Name { get { return "Voz de prueba"; } }
        public Globalization.CultureInfo Culture { get { return new Globalization.CultureInfo("es"); } }
    }

    internal sealed class SpeakCompletedEventArgs : EventArgs
    {
        public Exception Error { get { return null; } }
        public bool Cancelled { get { return false; } }
    }
}
