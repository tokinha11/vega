using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Xml;
using IOException = System.IO.IOException;

namespace Vega
{
    internal sealed class Overlay : Window
    {
        private const string Placeholder = "Escribe tu pregunta a Vega…";
        private const string IdleLabel = "Lista para responder";
        private const string SendLabel = "Enviar pregunta";
        private const string StopLabel = "Detener";
        private const double Gutter = 28;
        private const int SearchBudgetMs = 300;

        private static readonly Brush Ink = BrushOf("#EDF5FF");
        private static readonly Brush Muted = BrushOf("#B7C8E5");
        private static readonly Brush FocusColor = BrushOf("#9AF4FF");
        private static readonly Brush PanelEdge = BrushOf("#678EADE5");
        private static readonly Brush Hover = BrushOf("#273551");

        private readonly Canvas canvas = new Canvas();
        private readonly Grid content = new Grid();
        private readonly Orb orb = new Orb();
        private readonly StackPanel lower = new StackPanel();
        private readonly TranslateTransform rise = new TranslateTransform();
        private readonly ScaleTransform scale = new ScaleTransform(1, 1);
        private readonly TranslateTransform reveal = new TranslateTransform();
        private readonly TextBlock status = Text("", 11, BrushOf("#CCE3FF"));
        private readonly ScaleTransform[] signal = new ScaleTransform[3];
        private readonly TextBox prompt = new TextBox();
        private readonly Button send;
        private readonly Viewbox sendIcon = DrawIcon("M 12,19 L 12,5 M 6,11 L 12,5 L 18,11", 20, Ink);
        private readonly Viewbox stopIcon = DrawIcon("M 6,6 H 18 V 18 H 6 Z", 20, Ink);
        private readonly Button replay;
        private readonly Button close;
        private readonly Border answer;
        private readonly ScrollViewer answerBody;
        private readonly TextBlock caption = Text("RESPUESTA DE VEGA", 10, BrushOf("#C0D0EA"));
        private readonly TextBlock query = Text("", 15, Ink);
        private readonly TextBlock transcript = Text("", 14, BrushOf("#DCE8F9"));
        private readonly TextBlock notice = Text("", 14, Ink);
        private readonly StackPanel memoryConfirmation = new StackPanel { Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed };
        private readonly TextBlock suggestedMemory = Text("", 14, Ink);
        private readonly ScrollViewer suggestionPreview;
        private readonly Button rejectMemory;
        private readonly Func<MemoryStore> memoryStore;
        private readonly LocalChat chat = new LocalChat();
        private readonly Conversation conversation = new Conversation();
        private HistoryStore historyStore;
        private Guid? appendTarget;
        private bool savePendingTurn;
        private bool suggestPendingTurn;
        private long searchRevision;
        private ChatSettings lastChatSettings;
        private string lastAssistantName;
        private CancellationTokenSource request;
        private SpeechSynthesizer speech;
        private bool arriving;

        public Overlay() : this(null) { }

        internal Overlay(HistoryStore historyStore, Func<MemoryStore> memoryStore = null)
        {
            this.historyStore = historyStore;
            this.memoryStore = memoryStore ?? MemoryStore.ForCurrentUser;
            Title = "Vega";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
            Content = canvas;
            canvas.Children.Add(content);
            Closing += KeepWindow;
            PreviewKeyDown += OnPreviewKeyDown;

            var stages = new StackPanel();
            content.Children.Add(stages);
            orb.HorizontalAlignment = HorizontalAlignment.Center;
            orb.IsHitTestVisible = false;
            orb.RenderTransformOrigin = new Point(.5, .5);
            var flight = new TransformGroup();
            flight.Children.Add(scale);
            flight.Children.Add(rise);
            orb.RenderTransform = flight;
            stages.Children.Add(orb);
            stages.Children.Add(lower);
            lower.RenderTransform = reveal;

            var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 23,
                Margin = new Thickness(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Center };
            var meter = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0) };
            var heights = new[] { 5, 11, 7 };
            for (int i = 0; i < heights.Length; i++)
            {
                signal[i] = new ScaleTransform(1, 1);
                meter.Children.Add(new Border { Width = 2, Height = heights[i], CornerRadius = new CornerRadius(1),
                    Background = FocusColor, Margin = i == 0 ? new Thickness(0) : new Thickness(3, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5),
                    RenderTransform = signal[i] });
            }
            status.FontFamily = new FontFamily("Consolas");
            AutomationProperties.SetAutomationId(status, "VegaStatus");
            statusRow.Children.Add(meter);
            statusRow.Children.Add(status);
            lower.Children.Add(statusRow);

            var body = new StackPanel();
            caption.FontFamily = new FontFamily("Consolas");
            query.FontWeight = FontWeights.SemiBold;
            query.Margin = new Thickness(0, 3, 0, 6);
            transcript.LineHeight = 22;
            body.Children.Add(query);
            body.Children.Add(transcript);
            notice.Margin = new Thickness(0, 6, 0, 0);
            body.Children.Add(notice);
            answerBody = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var card = new StackPanel();
            card.Children.Add(caption);
            card.Children.Add(answerBody);
            var replayContent = new StackPanel { Orientation = Orientation.Horizontal };
            var replayInk = BrushOf("#D1E8FF");
            replayContent.Children.Add(DrawIcon("M 2,7 A 6,6 0 1 1 3,11 M 2,3 L 2,7 L 6,7", 15, replayInk));
            var replayText = Text("Reproducir de nuevo", 12, replayInk);
            replayText.Margin = new Thickness(8, 0, 0, 0);
            replayContent.Children.Add(replayText);
            replay = MakeButton("Reproducir de nuevo", replayContent, 0, 44, 9, Brushes.Transparent, Brushes.Transparent, Hover);
            replay.Click += delegate { Speak(); };
            replay.HorizontalAlignment = HorizontalAlignment.Right;
            card.Children.Add(replay);
            var preview = new StackPanel();
            preview.Children.Add(Text("¿Guardar este recuerdo?", 12, Muted));
            preview.Children.Add(suggestedMemory);
            suggestionPreview = new ScrollViewer { Content = preview, MaxHeight = 64,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Collapsed };
            card.Children.Add(suggestionPreview);
            rejectMemory = MakeMemoryButton("No guardar");
            rejectMemory.Click += delegate { CompleteMemory(false); };
            var acceptMemory = MakeMemoryButton("Guardar recuerdo");
            acceptMemory.Margin = new Thickness(8, 0, 0, 0);
            acceptMemory.Click += delegate { CompleteMemory(true); };
            memoryConfirmation.Children.Add(rejectMemory);
            memoryConfirmation.Children.Add(acceptMemory);
            card.Children.Add(memoryConfirmation);
            answer = Glass(card, 16, new Thickness(17, 15, 17, 15));
            answer.Margin = new Thickness(0, 0, 0, 12);
            answer.Visibility = Visibility.Collapsed;
            lower.Children.Add(answer);

            var bar = new Grid();
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var field = new Grid { Margin = new Thickness(0, 0, 6, 0) };
            prompt.FontSize = 15;
            prompt.Foreground = Ink;
            prompt.CaretBrush = Ink;
            prompt.VerticalContentAlignment = VerticalAlignment.Center;
            prompt.FocusVisualStyle = null;
            prompt.SpellCheck.IsEnabled = false;
            prompt.Template = InputTemplate();
            AutomationProperties.SetName(prompt, "Escribe tu pregunta a Vega");
            AutomationProperties.SetHelpText(prompt, "Pulsa Enter para enviar la pregunta. Usa «Vega, recuerda que…» para proponer un recuerdo local.");
            prompt.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Submit();
            };
            field.Children.Add(prompt);
            var watermark = Text(Placeholder, 15, BrushOf("#BDCCE6"));
            watermark.Margin = new Thickness(9, 0, 9, 0);
            watermark.TextWrapping = TextWrapping.NoWrap;
            watermark.TextTrimming = TextTrimming.CharacterEllipsis;
            watermark.IsHitTestVisible = false;
            field.Children.Add(watermark);
            prompt.TextChanged += delegate { watermark.Visibility = prompt.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            bar.Children.Add(field);

            send = MakeButton(SendLabel, sendIcon, 44, 44, 11, Brushes.Transparent, PanelEdge, Hover);
            send.Click += delegate
            {
                bool streaming = request != null;
                if (!streaming && speech == null) { Submit(); return; }
                if (streaming) Stop();
                else ReleaseVoice();
                SetState("ready", streaming ? "Respuesta detenida" : "Respuesta disponible");
            };
            Grid.SetColumn(send, 1);
            bar.Children.Add(send);
            lower.Children.Add(Glass(bar, 19, new Thickness(7)));
            var hint = Text("Enter para enviar · Esc para cerrar", 12, Muted);
            hint.Margin = new Thickness(0, 13, 0, 0);
            hint.TextAlignment = TextAlignment.Center;
            lower.Children.Add(hint);

            close = MakeButton("Cerrar (Esc)", DrawIcon("M 7,7 L 17,17 M 17,7 L 7,17", 18, Muted),
                44, 44, 9, Brushes.Transparent, Brushes.Transparent, Hover);
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Click += delegate { Dismiss(); };
            content.Children.Add(close);
            SetState("idle", IdleLabel);
        }

        public void InvokeFrom(Point tray)
        {
            if (!IsVisible)
            {
                SetState("idle", IdleLabel);
                Place(SystemParameters.ClientAreaAnimation ? (Point?)tray : null);
                Show();
            }
            Activate();
            Keyboard.Focus(prompt);
        }

        public void Dismiss()
        {
            Stop();
            if (IsVisible) Hide();
            ClearArrival();
            answer.Visibility = Visibility.Collapsed;
            transcript.Inlines.Clear();
            SetState("idle", IdleLabel);
        }

        public void NewConversation()
        {
            Dismiss();
            ClearConversation();
        }

        public void SettingsSaved(ChatSettings previous, ChatSettings saved)
        {
            if (previous != null && (previous.AutoSearch != saved.AutoSearch ||
                !string.Equals(previous.EmbeddingModel, saved.EmbeddingModel, StringComparison.Ordinal)))
                searchRevision++;
            if (EngineChanged(previous, saved) || EngineChanged(lastChatSettings, saved))
                NewConversation();
            if (!saved.SaveHistory && (WasSaving(previous) || WasSaving(lastChatSettings))) DetachHistory();
            if (!saved.SuggestMemories)
            {
                suggestPendingTurn = false;
                if (suggestionPreview.Visibility == Visibility.Visible)
                {
                    ClearMemoryConfirmation();
                    Place(null);
                }
            }
            lastChatSettings = saved;
            lastAssistantName = saved.AssistantName;
        }

        internal HistoryStore History
        {
            get { return historyStore ?? (historyStore = HistoryStore.ForCurrentUser()); }
        }

        internal string ResumeThread(Guid id)
        {
            var thread = History.ReadThread(id);
            if (thread == null) return "Este hilo ya no está en el historial.";
            var settings = ReadSettings();
            if (settings == null)
                return "No se pudo leer la configuración. Revísala y vuelve a intentar retomar el hilo.";
            if (!SameEngine(thread.Provider, thread.ModelId, settings))
                return "Para retomar este hilo, selecciona " + thread.Provider + " y el modelo «" + thread.ModelId +
                    "» en «Configuración…», guarda los cambios y vuelve a intentarlo.";

            NewConversation();
            foreach (var turn in thread.Turns) conversation.Add(turn.Item1, turn.Item2, id);
            lastChatSettings = settings;
            appendTarget = id;
            return null;
        }

        internal bool DeleteThread(Guid id)
        {
            bool deleted = History.DeleteThread(id);
            if (deleted) searchRevision++;
            if (appendTarget == id || conversation.ContainsThread(id)) NewConversation();
            return deleted;
        }

        internal static bool IsHistoryError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is SecurityException ||
                error is CryptographicException || error is ArgumentException ||
                error is DllNotFoundException || error is EntryPointNotFoundException;
        }

        private static bool EngineChanged(ChatSettings previous, ChatSettings current)
        {
            return previous != null && !SameEngine(previous.Provider, previous.ModelId, current);
        }

        private static bool SameEngine(ChatProvider provider, string modelId, ChatSettings settings)
        {
            return provider == settings.Provider && string.Equals(modelId, settings.ModelId, StringComparison.Ordinal);
        }

        private static bool WasSaving(ChatSettings settings)
        {
            return settings != null && settings.SaveHistory;
        }

        private void DetachHistory()
        {
            appendTarget = null;
            savePendingTurn = false;
        }

        private void ClearConversation()
        {
            DetachHistory();
            conversation.Clear();
            lastChatSettings = null;
            ClearPrompt();
            query.Text = notice.Text = "";
            notice.Visibility = replay.Visibility = Visibility.Collapsed;
        }

        private void ClearPrompt()
        {
            // Clear both the draft and Undo/Redo so private or previous-thread text cannot return.
            prompt.IsUndoEnabled = false;
            prompt.Clear();
            prompt.IsUndoEnabled = true;
        }

        private void KeepWindow(object sender, CancelEventArgs e)
        {
            e.Cancel = true;
            Dismiss();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Dismiss();
        }

        private void Place(Point? tray)
        {
            ClearArrival();
            var work = SystemParameters.WorkArea;
            bool hasAnswer = answer.Visibility == Visibility.Visible;
            content.Width = Math.Min(552, work.Width - 2 * Gutter);
            orb.Width = Math.Min(hasAnswer ? 238 : 440, Math.Min(content.Width, work.Height * (hasAnswer ? .42 : .72) * 440 / 382));
            // Keep the viewport still as text arrives, including when a reader scrolls back.
            double suggestionSpace = suggestionPreview.Visibility == Visibility.Visible ? suggestionPreview.MaxHeight + 4 : 0;
            answerBody.Height = Math.Max(60, Math.Min(260, work.Height - orb.Width * 382 / 440 - 300 - suggestionSpace));
            // Flush descendant changes before reading the size cached by the Canvas child.
            if (IsVisible) content.UpdateLayout();
            content.Measure(new Size(content.Width, double.PositiveInfinity));
            var size = content.DesiredSize;
            var bounds = new Rect(work.Left + (work.Width - size.Width) / 2 - Gutter,
                work.Top + (work.Height - size.Height) / 2 - Gutter, size.Width + 2 * Gutter, size.Height + 2 * Gutter);
            var origin = new Point(bounds.Left + Gutter, bounds.Top + Gutter);
            var center = new Point(origin.X + size.Width / 2, origin.Y + orb.DesiredSize.Height / 2);
            if (tray.HasValue) bounds.Union(new Rect(tray.Value.X - 20, tray.Value.Y - 20, 40, 40));
            // Enlarge the transparent surface just for the flight so the tray origin is not clipped.
            Width = bounds.Width;
            Height = bounds.Height;
            Left = bounds.Left;
            Top = bounds.Top;
            Canvas.SetLeft(content, origin.X - bounds.Left);
            Canvas.SetTop(content, origin.Y - bounds.Top);
            if (!tray.HasValue) return;

            arriving = true;
            Vector offset = tray.Value - center;
            rise.BeginAnimation(TranslateTransform.XProperty, Flight(offset.X, offset.X * .32));
            rise.BeginAnimation(TranslateTransform.YProperty, Flight(offset.Y, offset.Y * .12));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Flight(.065, .55, 1));
            var finish = Flight(.065, .55, 1);
            finish.Completed += delegate { if (arriving) Place(null); };
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, finish);
            orb.BeginAnimation(OpacityProperty, Flight(.6, 1, 1));
            lower.BeginAnimation(OpacityProperty, Reveal(0, 1));
            close.BeginAnimation(OpacityProperty, Reveal(0, 1));
            reveal.BeginAnimation(TranslateTransform.YProperty, Reveal(10, 0));
        }

        private void ClearArrival()
        {
            if (!arriving) return;
            arriving = false;
            rise.BeginAnimation(TranslateTransform.XProperty, null);
            rise.BeginAnimation(TranslateTransform.YProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            orb.BeginAnimation(OpacityProperty, null);
            lower.BeginAnimation(OpacityProperty, null);
            close.BeginAnimation(OpacityProperty, null);
            reveal.BeginAnimation(TranslateTransform.YProperty, null);
        }

        private static DoubleAnimationUsingKeyFrames Flight(double start, double midway, double end = 0)
        {
            var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(480) };
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(midway, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(264)), new KeySpline(.26, .06, .65, .55)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(end, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(480)), new KeySpline(.25, .55, .3, 1)));
            return animation;
        }

        private static DoubleAnimationUsingKeyFrames Reveal(double start, double end)
        {
            var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(420) };
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(end, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420)), new QuadraticEase()));
            return animation;
        }

        private void Submit()
        {
            string text = prompt.Text;
            if (string.IsNullOrWhiteSpace(text)) { Keyboard.Focus(prompt); return; }
            var settings = ReadSettings();
            string memory;
            if (MemoryCommand.TryRead(text, lastAssistantName, out memory))
                ConfirmMemory(memory);
            else
                Search(text.Trim(), settings);
        }

        private void ConfirmMemory(string text)
        {
            ClearPrompt();
            Stop();
            if (string.IsNullOrWhiteSpace(text) || text.Length > MemoryStore.MaxTextLength)
            {
                BeginAnswer("");
                SetState("ready", "Recuerdo no guardado");
                ShowNotice(string.IsNullOrWhiteSpace(text) ? "El recuerdo no puede estar vacío." :
                    "El recuerdo no puede superar " + MemoryStore.MaxTextLength + " unidades UTF-16.");
                return;
            }
            memoryConfirmation.Visibility = Visibility.Visible;
            BeginAnswer(text);
            SetState("ready", "¿Guardar este recuerdo?");
            Keyboard.Focus(rejectMemory);
        }

        private void CompleteMemory(bool accepted)
        {
            if (!IsVisible || memoryConfirmation.Visibility != Visibility.Visible) return;
            bool suggested = suggestionPreview.Visibility == Visibility.Visible;
            string text = suggested ? suggestedMemory.Text : query.Text;
            ClearMemoryConfirmation();
            if (accepted && suggested) accepted = CanSuggest(lastChatSettings, ReadSettings());
            string outcome = "No se guardó ningún recuerdo.";
            string state = "Recuerdo no guardado";
            if (accepted)
            {
                try
                {
                    memoryStore().Add(text);
                    outcome = "Recuerdo guardado en este equipo.";
                    state = "Recuerdo guardado";
                }
                catch (Exception error)
                {
                    if (!MemoryStore.IsStorageError(error) && !(error is ArgumentException || error is InvalidOperationException)) throw;
                    outcome = "No se pudo guardar el recuerdo. Revisa el acceso o el espacio para recuerdos.";
                }
            }
            if (!suggested) SetState("ready", state);
            Place(null);
            ShowNotice(outcome);
            Keyboard.Focus(prompt);
        }

        private void ClearMemoryConfirmation()
        {
            if (memoryConfirmation.Visibility != Visibility.Visible) return;
            memoryConfirmation.Visibility = Visibility.Collapsed;
            if (suggestionPreview.Visibility == Visibility.Visible)
            {
                suggestionPreview.Visibility = Visibility.Collapsed;
                suggestedMemory.Text = "";
            }
            else
            {
                caption.Text = "RECUERDOS PERSONALES";
                query.Text = "";
            }
        }

        private ChatSettings ReadSettings()
        {
            try
            {
                var settings = SettingsStore.ForCurrentUser().Load();
                lastAssistantName = settings.AssistantName;
                return settings;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException || error is XmlException ||
                    error is SecurityException)) throw;
                return null;
            }
        }

        private void BeginAnswer(string text)
        {
            caption.Text = memoryConfirmation.Visibility == Visibility.Visible ? "RECUERDO PROPUESTO" : "RESPUESTA DE VEGA";
            query.Text = text;
            transcript.Inlines.Clear();
            notice.Visibility = replay.Visibility = Visibility.Collapsed;
            answer.Visibility = Visibility.Visible;
            answerBody.ScrollToTop();
            Place(null);
        }

        private async void Search(string text, ChatSettings settings)
        {
            Stop();
            if (settings == null)
            {
                BeginAnswer("");
                ShowIssue("No se pudo leer la configuración. Revisa el archivo de configuración y vuelve a intentarlo.");
                return;
            }
            if (EngineChanged(lastChatSettings, settings)) ClearConversation();
            if (!settings.SaveHistory && WasSaving(lastChatSettings)) DetachHistory();
            lastChatSettings = settings;
            BeginAnswer(text);

            if (string.IsNullOrWhiteSpace(settings.ModelId))
            {
                ShowIssue("Elige un modelo local en «Configuración…» desde el menú del icono de Vega en la bandeja.");
                return;
            }

            string[] personalMemories = null;
            if (!settings.AutoSearch && settings.UseMemories)
            {
                try
                {
                    var saved = memoryStore().List();
                    personalMemories = saved.Where(memory => memory.IsReadable).Select(memory => memory.Text).ToArray();
                    if (personalMemories.Length != saved.Length)
                        ShowNotice("No se pudieron leer algunos recuerdos personales. Esos recuerdos no se enviaron.");
                }
                catch (Exception error)
                {
                    if (!MemoryStore.IsStorageError(error)) throw;
                    ShowIssue("No se pudieron leer los recuerdos personales. Revisa el acceso o desactiva «Usar recuerdos».");
                    return;
                }
            }

            using (var pending = new CancellationTokenSource())
            {
                request = pending;
                savePendingTurn = settings.SaveHistory;
                suggestPendingTurn = settings.SuggestMemories;
                SetState("thinking", "Generando respuesta…");
                string failure = null;
                try
                {
                    if (settings.AutoSearch && text.Length <= 500)
                    {
                        string model = settings.EmbeddingModel;
                        if (string.IsNullOrWhiteSpace(model))
                            ShowNotice("Configura un modelo de embeddings local para usar la búsqueda automática.");
                        else
                        {
                            long revision = searchRevision, memories = MemoryStore.Revision;
                            string[] matches = await RetrieveAsync(model, text, pending.Token);
                            if (!IsVisible || pending.IsCancellationRequested || !ReferenceEquals(request, pending)) return;

                            var current = ReadSettings();
                            // A timed-out or failed lookup can proceed if settings are unreadable, but not to a known stale engine.
                            if (current == null ? matches != null : EngineChanged(settings, current))
                                throw new InvalidOperationException("La configuración cambió o no se pudo leer. Revisa el modelo activo e inténtalo de nuevo.");
                            if (matches != null && matches.Length != 0 && current.AutoSearch &&
                                string.Equals(model, current.EmbeddingModel, StringComparison.Ordinal) &&
                                revision == searchRevision && memories == MemoryStore.Revision)
                                personalMemories = matches;
                        }
                    }
                    // Search excerpts use the same untrusted user-message transport as personal memories.
                    await chat.StreamAsync(settings.Provider.ToString(), settings.ModelId, settings.SystemPrompt, text,
                        delta => Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!IsVisible || !ReferenceEquals(request, pending)) return;
                            bool follow = answerBody.VerticalOffset >= answerBody.ScrollableHeight;
                            transcript.Inlines.Add(new Run(delta));
                            if (follow) answerBody.ScrollToEnd();
                        })), pending.Token, conversation.Snapshot(), personalMemories);
                }
                catch (OperationCanceledException)
                {
                    if (!pending.IsCancellationRequested) failure = "La respuesta local se interrumpió. Inténtalo de nuevo.";
                }
                catch (InvalidOperationException error) { failure = error.Message; }

                // Queue completion after any deltas already posted, even on a synchronous failure.
                await Dispatcher.InvokeAsync(delegate
                {
                    if (!IsVisible || !ReferenceEquals(request, pending)) return;
                    request = null;
                    bool shouldSave = savePendingTurn;
                    bool couldSuggest = suggestPendingTurn;
                    savePendingTurn = suggestPendingTurn = false;
                    if (failure != null) { ShowIssue(failure); return; }
                    string reply = transcript.Text;
                    bool propose = couldSuggest && MemoryCommand.IsSuggestion(text);
                    var current = shouldSave || propose ? ReadSettings() : null;
                    Guid? threadId = shouldSave ? SaveTurn(settings, current, text, reply) : null;
                    conversation.Add(text, reply, threadId);
                    replay.Visibility = Visibility.Visible;
                    if (propose && CanSuggest(settings, current))
                    {
                        suggestedMemory.Text = text;
                        suggestionPreview.Visibility = memoryConfirmation.Visibility = Visibility.Visible;
                        suggestionPreview.ScrollToTop();
                    }
                    Place(null);
                    Speak();
                });
            }
        }

        private async Task<string[]> RetrieveAsync(string model, string text, CancellationToken pending)
        {
            var clock = Stopwatch.StartNew();
            var deadline = Task.Delay(SearchBudgetMs, pending);
            var cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            var history = historyStore;
            var lookup = Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                return SemanticSearch.FindAsync(chat, memoryStore(), history ?? HistoryStore.ForCurrentUser(),
                    model, text, true, token);
            }, token);

            if (await Task.WhenAny(lookup, deadline) != lookup || clock.ElapsedMilliseconds >= SearchBudgetMs)
            {
                DiscardLookup(lookup, cancellation);
                pending.ThrowIfCancellationRequested();
                ShowNotice("La búsqueda automática superó los 300 ms. Vega continuará sin contexto recuperado.");
                return null;
            }

            using (cancellation)
            {
                try { return await lookup; }
                catch (Exception)
                {
                    pending.ThrowIfCancellationRequested();
                    ShowNotice("No se pudo completar la búsqueda automática. Vega continuará sin contexto recuperado.");
                    return null;
                }
            }
        }

        private static async void DiscardLookup(Task lookup, CancellationTokenSource cancellation)
        {
            // Cancellation callbacks may block; neither they nor late results belong on the response path.
            using (cancellation)
            {
                var cancel = Task.Run((Action)cancellation.Cancel);
                try { await lookup.ConfigureAwait(false); }
                catch (Exception) { } // Observe any late fault without exposing its contents.
                try { await cancel.ConfigureAwait(false); }
                catch (AggregateException) { }
            }
        }

        private static bool CanSuggest(ChatSettings submitted, ChatSettings current)
        {
            return current != null && current.SuggestMemories && !EngineChanged(submitted, current);
        }

        private Guid? SaveTurn(ChatSettings submitted, ChatSettings current, string question, string reply)
        {
            if (current == null)
            {
                ShowNotice("No se guardó este intercambio: no se pudo leer la configuración.");
                return null;
            }
            if (!current.SaveHistory) { DetachHistory(); return null; }
            if (EngineChanged(submitted, current))
            {
                ShowNotice("No se guardó este intercambio porque cambió el motor o el modelo activo.");
                return null;
            }
            try
            {
                if (!appendTarget.HasValue)
                    appendTarget = History.CreateThread(submitted.Provider, submitted.ModelId, question, reply);
                else if (!History.AppendTurn(appendTarget.Value, question, reply))
                {
                    DetachHistory();
                    ShowNotice("No se guardó este intercambio: el hilo ya no está en el historial.");
                }
                return appendTarget;
            }
            catch (Exception error)
            {
                if (!IsHistoryError(error)) throw;
                ShowNotice("No se pudo guardar este intercambio. La respuesta sigue disponible aquí. Revisa el acceso a la carpeta de Vega.");
                return null;
            }
        }

        private void ShowIssue(string message)
        {
            ShowNotice(message);
            SetState("ready", "No se pudo responder");
        }

        private void ShowNotice(string message)
        {
            notice.Text = message;
            notice.Visibility = Visibility.Visible;
            answerBody.ScrollToEnd();
        }

        private void SetState(string name, string label)
        {
            orb.SetState(name);
            status.Text = label.ToUpperInvariant();
            bool busy = name == "thinking" || name == "speaking";
            send.Content = busy ? stopIcon : sendIcon;
            send.ToolTip = busy ? StopLabel : SendLabel;
            AutomationProperties.SetName(send, busy ? StopLabel : SendLabel);
            replay.IsEnabled = name != "speaking";
            bool pulse = SystemParameters.ClientAreaAnimation && name == "speaking";
            for (int i = 0; i < signal.Length; i++)
            {
                signal[i].BeginAnimation(ScaleTransform.ScaleYProperty, pulse
                    ? new DoubleAnimation(1, .35, TimeSpan.FromMilliseconds(500)) { AutoReverse = true,
                        RepeatBehavior = new RepeatBehavior(4), BeginTime = TimeSpan.FromMilliseconds(125 * i) }
                    : null);
            }
        }

        private void Stop()
        {
            ClearMemoryConfirmation();
            var previous = request;
            request = null;
            savePendingTurn = suggestPendingTurn = false;
            if (previous != null) previous.Cancel();
            ReleaseVoice();
        }

        private void ReleaseVoice()
        {
            var previous = speech;
            speech = null;
            if (previous == null) return;
            previous.SpeakCompleted -= VoiceCompleted;
            // Disposing the synthesizer also aborts its pending speech.
            previous.Dispose();
        }

        private void Speak()
        {
            if (TryVoice()) SetState("speaking", "Reproduciendo respuesta");
            else FinishSpeech();
        }

        private bool TryVoice()
        {
            try
            {
                speech = new SpeechSynthesizer();
                foreach (var voice in speech.GetInstalledVoices())
                {
                    if (!voice.Enabled || voice.VoiceInfo.Culture.TwoLetterISOLanguageName != "es") continue;
                    speech.SelectVoice(voice.VoiceInfo.Name);
                    speech.SpeakCompleted += VoiceCompleted;
                    speech.SpeakAsync(transcript.Text);
                    return true;
                }
            }
            catch (InvalidOperationException) { }
            catch (NotSupportedException) { }
            catch (ArgumentException) { }
            catch (COMException) { }
            ReleaseVoice();
            return false;
        }

        private void VoiceCompleted(object sender, SpeakCompletedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (IsVisible && ReferenceEquals(sender, speech)) FinishSpeech();
            }));
        }

        private void FinishSpeech()
        {
            ReleaseVoice();
            SetState("ready", "Respuesta disponible");
        }

        private static Color ColorOf(string value) { return (Color)ColorConverter.ConvertFromString(value); }
        private static Brush BrushOf(string value) { return new SolidColorBrush(ColorOf(value)); }

        private static Brush Gradient(string start, string mid, string end)
        {
            var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            gradient.GradientStops.Add(new GradientStop(ColorOf(start), 0));
            gradient.GradientStops.Add(new GradientStop(ColorOf(mid), .62));
            gradient.GradientStops.Add(new GradientStop(ColorOf(end), 1));
            return gradient;
        }

        private static TextBlock Text(string value, double size, Brush color)
        {
            return new TextBlock { Text = value, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center };
        }

        private static Viewbox DrawIcon(string data, double size, Brush color)
        {
            var icon = new Canvas { Width = 24, Height = 24, IsHitTestVisible = false };
            icon.Children.Add(new Path { Data = Geometry.Parse(data), Stroke = color, StrokeThickness = 1.65,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
            return new Viewbox { Width = size, Height = size, Child = icon };
        }

        private static Border Glass(UIElement child, double radius, Thickness padding)
        {
            return new Border { Child = child, CornerRadius = new CornerRadius(radius), Padding = padding,
                Background = Gradient("#EE162139", "#ED0D1327", "#EE19172E"), BorderBrush = PanelEdge, BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 10, Direction = 270, Color = ColorOf("#030510"), Opacity = .46 } };
        }

        private static Button MakeMemoryButton(string name)
        {
            return MakeButton(name, Text(name, 12, Ink), 0, 44, 9, Brushes.Transparent, PanelEdge, Hover);
        }

        private static Button MakeButton(string name, object icon, double width, double height, double radius,
            Brush background, Brush edge, Brush hover)
        {
            var button = new Button { Content = icon, Height = height, Cursor = Cursors.Hand, ToolTip = name, FocusVisualStyle = null };
            if (width > 0) button.Width = width;
            AutomationProperties.SetName(button, name);
            var frame = new FrameworkElementFactory(typeof(Border), "Frame");
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            frame.SetValue(Border.BackgroundProperty, background);
            frame.SetValue(Border.BorderBrushProperty, edge);
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.PaddingProperty, width > 0 ? new Thickness(0) : new Thickness(8, 0, 8, 0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            frame.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            template.Triggers.Add(Trigger(UIElement.IsMouseOverProperty, true, Border.BackgroundProperty, hover));
            template.Triggers.Add(Trigger(UIElement.IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, FocusColor));
            template.Triggers.Add(Trigger(UIElement.IsEnabledProperty, false, UIElement.OpacityProperty, .55));
            button.Template = template;
            return button;
        }

        private static ControlTemplate InputTemplate()
        {
            var frame = new FrameworkElementFactory(typeof(Border), "Frame");
            frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            frame.SetValue(Border.PaddingProperty, new Thickness(8, 0, 8, 0));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            host.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            frame.AppendChild(host);
            var template = new ControlTemplate(typeof(TextBox)) { VisualTree = frame };
            template.Triggers.Add(Trigger(UIElement.IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, FocusColor));
            return template;
        }

        private static Trigger Trigger(DependencyProperty condition, object value, DependencyProperty property, object result)
        {
            var trigger = new Trigger { Property = condition, Value = value };
            trigger.Setters.Add(new Setter(property, result, "Frame"));
            return trigger;
        }
    }
}
