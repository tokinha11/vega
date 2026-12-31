using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Vega;

internal static partial class OverlayTests
{
    private const string Mic = "Dictar (F8)", StopMic = "Detener dictado (F8)", Send = "Enviar pregunta";
    private const string Processing = "Transcribiendo…", Dictated = "Dictado añadido al borrador.";

    private static void DictationLayout()
    {
        string size = Path.Combine(scratch, "dictation-narrow.txt");
        File.WriteAllText(size, "240|270");
        Action<Overlay> adjacent = w =>
        {
            var mic = ScreenBounds(w, FindButton(w, Mic));
            var send = ScreenBounds(w, FindButton(w, Send));
            Near(mic.Bottom, send.Bottom);
            Equal(true, mic.Right <= send.Left && send.Left - mic.Right <= 7);
            Equal(true, ScreenBounds(w, ChatPanel(w)).Contains(mic));
            Equal(true, ScreenBounds(w, ChatPanel(w)).Contains(send));
        };
        WithOverlay(adjacent);
        WithOverlay(w => { Near(240, ChatPanel(w).ActualWidth); adjacent(w); }, panelSizePath: size);
    }

    private static TextBox Draft(Overlay w) { return Controls(w).OfType<TextBox>().Single(); }

    private static void DictationEditsCurrentDraft()
    {
        var voice = new DictationDouble();
        var history = new HistoryStore(Path.Combine(scratch, "luz-dictation", "history.sqlite3"));
        WithOverlay(w =>
        {
            SetHistory(w, true);
            var draft = Draft(w);
            Equal(false, FindButton(w, Send).IsEnabled);
            draft.Text = "Borrador";
            KeyOn(w, draft, Key.F8);
            Wait(() => VisibleText(w, "Grabando · 0:09"));
            Equal(true, Controls(w).OfType<TextBlock>().Any(t => t.IsVisible && t.Text.Contains("▅")));
            Equal(false, FindButton(w, Send).IsEnabled);
            Equal(false, FindButton(w, "Recortar pantalla").IsEnabled);
            draft.Text = "Borrador editado\n";
            draft.Select(3, 5);
            KeyOn(w, draft, Key.Enter);
            Click(w, StopMic);
            Wait(() => VisibleText(w, Processing));
            Equal(false, FindButton(w, Mic).IsEnabled);
            KeyOn(w, draft, Key.F8);
            KeyOn(w, draft, Key.Enter);
            Equal(1, voice.Takes.Count);
            Equal("Borrador editado\n", draft.Text);
            voice.Last.Text.SetResult("  Texto de prueba.  ");
            Wait(() => VisibleText(w, Dictated));
            Equal("Borrador editado\nTexto de prueba.", draft.Text);
            Equal(3, draft.SelectionStart);
            Equal(5, draft.SelectionLength);
            Equal(true, FindButton(w, Send).IsEnabled);
            Equal(true, FindButton(w, "Recortar pantalla").IsEnabled);
            Equal(0, LocalChat.Calls);
            Equal(null, System.Speech.Synthesis.SpeechSynthesizer.Spoken);
            Equal(0, history.ListThreads().Length);
            KeyOn(w, draft, Key.Enter);
            Equal(1, LocalChat.Calls);
            Equal("Borrador editado\nTexto de prueba.", LocalChat.Question);
        }, history, createDictation: voice.Create);
    }

    private static void DictationErrors()
    {
        var voice = new DictationDouble();
        WithOverlay(w =>
        {
            var draft = Draft(w);
            draft.Text = "Conservar";
            foreach (var message in new[] { "No se encontró un micrófono.", "No hay permiso para usar el micrófono." })
            {
                voice.StartError = message;
                Click(w, Mic);
                Wait(() => VisibleText(w, message));
                Equal("Conservar", draft.Text);
                Equal(true, FindButton(w, Mic).IsEnabled);
                Equal(true, FindButton(w, Send).IsEnabled);
            }
            voice.StartError = null;
            Click(w, Mic);
            Wait(() => VisibleText(w, "Grabando · 0:09"));
            KeyOn(w, draft, Key.F8);
            Wait(() => VisibleText(w, Processing));
            voice.Last.Text.SetResult("  ");
            Wait(() => VisibleText(w, "No se detectó voz."));
            Equal("Conservar", draft.Text);
            Equal(0, LocalChat.Calls);
        }, createDictation: voice.Create);
    }

    private static void DictationCancellation()
    {
        var voice = new DictationDouble();
        WithOverlay(w =>
        {
            var draft = Draft(w);
            draft.Text = "Borrador";
            Click(w, Mic);
            Wait(() => VisibleText(w, "Grabando · 0:09"));
            KeyOn(w, draft, Key.Escape);
            var recording = voice.Last;
            Equal(true, recording.Token.IsCancellationRequested);
            Wait(() => recording.Session.Completion.IsCompleted);
            Equal(false, recording.Text.Task.IsCompleted);
            Equal(true, w.IsVisible && draft.IsVisible);
            Equal("Borrador", draft.Text);
            Click(w, Mic);
            Wait(() => VisibleText(w, "Grabando · 0:09"));
            Click(w, StopMic);
            Wait(() => VisibleText(w, Processing));
            var abandoned = voice.Last;
            KeyOn(w, draft, Key.Escape);
            Equal(true, abandoned.Token.IsCancellationRequested);
            Equal(true, VisibleText(w, "Dictado cancelado."));
            Click(w, Mic);
            Wait(() => VisibleText(w, "Grabando · 0:09"));
            abandoned.Text.SetResult("Texto obsoleto");
            Wait(() => abandoned.Session.Completion.IsCompleted);
            Equal(true, VisibleText(w, "Grabando · 0:09"));
            Equal("Borrador", draft.Text);
            Click(w, StopMic);
            Wait(() => VisibleText(w, Processing));
            voice.Last.Text.SetResult("Nuevo");
            Wait(() => VisibleText(w, Dictated));
            Equal("Borrador Nuevo", draft.Text);
            Equal(0, LocalChat.Calls);
        }, createDictation: voice.Create);
    }

    private static void DictationLifecycle()
    {
        var voice = new DictationDouble();
        WithIdleOverlay((w, step) =>
        {
            var draft = Draft(w);
            draft.Text = "Conservar";
            foreach (Action close in new Action[] { () => Click(w, "Minimizar al orbe"),
                () => Click(w, "Cerrar (Esc)"), () => w.Hide(), () => SetHistory(w, true), w.NewConversation })
            {
                Click(w, Mic);
                Wait(() => VisibleText(w, "Grabando · 0:09"));
                step(0, OutsideVega);
                step(61000, OutsideVega);
                Equal(true, draft.IsVisible);
                Click(w, StopMic);
                Wait(() => VisibleText(w, Processing));
                step(122000, OutsideVega);
                Equal(true, draft.IsVisible);
                close();
                var abandoned = voice.Last;
                Equal(true, abandoned.Token.IsCancellationRequested);
                string expected = draft.Text;
                abandoned.Text.SetResult("Texto obsoleto");
                Wait(() => abandoned.Session.Completion.IsCompleted);
                Equal(expected, draft.Text);
                w.InvokeFromHotkey(new Point());
                Equal(false, VisibleText(w, Processing));
            }
            Equal("", draft.Text);
            Equal(0, LocalChat.Calls);
        }, createDictation: voice.Create);
    }

    private static void DictationRespectsComposerModes()
    {
        var voice = new DictationDouble();
        var attachment = new TaskCompletionSource<string>();
        WithOverlay(w =>
        {
            var draft = Draft(w);
            Click(w, "Recortar pantalla");
            Equal(false, FindButton(w, Mic).IsEnabled);
            KeyOn(w, draft, Key.F8);
            Equal(0, voice.Takes.Count);
            attachment.SetResult("Adjunto de prueba");
            Wait(() => VisibleText(w, "Adjunto de prueba"));
            Click(w, Mic);
            Wait(() => VisibleText(w, "Grabando · 0:09"));
            var remove = FindButton(w, "Quitar contexto adjunto");
            Equal(false, remove.IsEnabled);
            KeyOn(w, draft, Key.Escape);
            Equal(true, remove.IsEnabled);
            Equal(true, VisibleText(w, "Adjunto de prueba"));
            Submit(w, "Pantalla");
            Equal("Adjunto de prueba", LocalChat.ScreenText);
            Equal(false, FindButton(w, Mic).IsEnabled);
            KeyOn(w, draft, Key.F8);
            Equal(1, voice.Takes.Count);
            Complete(w, "Respuesta de pantalla");

            Submit(w, "Pregunta");
            Complete(w, "Respuesta");
            var editor = Edit(w, "Edición");
            Equal(false, FindButton(w, Mic).IsEnabled);
            KeyOn(w, editor, Key.F8);
            Equal(1, voice.Takes.Count);
            KeyOn(w, editor, Key.Escape);
            Click(w, Mic);
            Equal(false, FindButton(w, "Editar mensaje").IsEnabled);
            Equal(false, FindButton(w, "Regenerar respuesta").IsEnabled);
            Equal(false, LastReadButton(w).IsEnabled);
            KeyOn(w, draft, Key.Escape);
            Equal(true, FindButton(w, "Editar mensaje").IsEnabled);
            Equal(true, FindButton(w, "Regenerar respuesta").IsEnabled);
            Equal(true, LastReadButton(w).IsEnabled);
        }, pickScreen: (window, mode) => attachment.Task, createDictation: voice.Create);
    }

    private sealed class DictationDouble
    {
        internal readonly List<Take> Takes = new List<Take>();
        internal string StartError;
        internal Take Last { get { return Takes.Last(); } }

        internal DictationSession Create(CancellationToken token)
        {
            var take = new Take(token);
            var error = StartError;
            take.Session = new DictationSession(() => new SampleMic(error), take, token, () => TimeSpan.FromSeconds(9));
            Takes.Add(take);
            return take.Session;
        }

        internal sealed class Take : IWhisperTranscriber
        {
            internal readonly CancellationToken Token;
            internal readonly TaskCompletionSource<string> Text = new TaskCompletionSource<string>();
            internal DictationSession Session;
            internal Take(CancellationToken token) { Token = token; }
            public Task<string> TranscribeAsync(byte[] pcm, CancellationToken token) { return Text.Task; }
        }
    }

    private sealed class PreviewWhisper : IWhisperTranscriber
    {
        public async Task<string> TranscribeAsync(byte[] pcm, CancellationToken token)
        {
            await Task.Delay(900, token).ConfigureAwait(false);
            return "Texto de ejemplo del dictado local.";
        }
    }

    private sealed class SampleMic : IMicrophoneCapture
    {
        private readonly string error;
        private bool supplied;
        internal SampleMic(string error = null) { this.error = error; }
        public void Start() { if (error != null) throw new InvalidOperationException(error); }
        public int Read(byte[] data, int offset, int count)
        {
            if (supplied) return 0;
            supplied = true;
            data[offset + 1] = 64;
            return 2;
        }
        public void Stop() { }
        public void Dispose() { }
    }
}
