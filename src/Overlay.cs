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
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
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
        private const double Edge = 12;
        private const double DockWidth = 136;
        private const double DockHeight = DockWidth * 730 / 848;
        private const double DragThreshold = 5;
        private const int SearchBudgetMs = 300;
        private const int FoldAfterMs = 60000, RestoreAfterMs = 300;
        private static readonly Size DockSize = new Size(DockWidth, DockHeight);

        private static readonly Brush Ink = BrushOf("#EDF5FF");
        private static readonly Brush Muted = BrushOf("#B7C8E5");
        private static readonly Brush FocusColor = BrushOf("#9AF4FF");
        private static readonly Brush PanelEdge = BrushOf("#678EADE5");
        private static readonly Brush Hover = BrushOf("#273551");

        private readonly Canvas canvas = new Canvas();
        private readonly Canvas dock = new Canvas { Width = DockWidth, Height = DockHeight };
        private readonly Orb orb;
        private readonly Button orbButton;
        private readonly Func<long> idleMilliseconds;
        private readonly DispatcherTimer chatIdleTimer = new DispatcherTimer(DispatcherPriority.Background)
            { Interval = TimeSpan.FromMilliseconds(50) };
        private bool autoFolded;
        private long? idleOrHoverSince;
        private readonly StackPanel lower = new StackPanel();
        private readonly Border panel;
        private readonly ToggleButton pin;
        private readonly Brush fieldBackground = BrushOf("#101927");
        private readonly Brush fieldEdge = BrushOf("#7391B7");
        private readonly Button cropScreen, selectScreenText, removeScreenContext;
        private readonly Border contextPreview;
        private readonly TextBlock contextQuote = Text("", 12, Muted);
        private readonly TextBlock contextError = Text("", 12, Ink);
        private readonly Func<Window, bool, Task<string>> pickScreen;
        private string screenContext;
        private bool pickingScreen, keepScreenSelection;
        private readonly OrbPositionStore positionStore;
        private readonly Func<Rect[]> workAreas;
        private Point? dockPosition, pointerStart;
        private Point dragOrigin;
        private bool dragging;
        private readonly TextBlock status = Text("", 11, BrushOf("#CCE3FF"));
        private readonly ScaleTransform[] signal = new ScaleTransform[3];
        private readonly TextBox prompt = new TextBox();
        private readonly Button send;
        private readonly Viewbox sendIcon = DrawIcon("M 12,19 L 12,5 M 6,11 L 12,5 L 18,11", 18, BrushOf("#0C2532"));
        private readonly Viewbox stopIcon = DrawIcon("M 6,6 H 18 V 18 H 6 Z", 18, BrushOf("#0C2532"));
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

        public Overlay() : this(null, positionPath: OrbPositionStore.CurrentUserPath()) { }

        internal Overlay(HistoryStore historyStore, Func<MemoryStore> memoryStore = null,
            Func<Window, bool, Task<string>> pickScreen = null, Func<Rect[]> workAreas = null, string positionPath = null,
            Func<Point?> cursorScreenPosition = null, Func<long> idleMilliseconds = null)
        {
            if (idleMilliseconds == null)
            {
                var clock = Stopwatch.StartNew();
                idleMilliseconds = () => clock.ElapsedMilliseconds;
            }
            this.idleMilliseconds = idleMilliseconds;
            orb = new Orb(cursorScreenPosition, idleMilliseconds) { Width = DockWidth, Height = DockHeight };
            this.historyStore = historyStore;
            this.memoryStore = memoryStore ?? MemoryStore.ForCurrentUser;
            this.pickScreen = pickScreen ?? ScreenSelection.PickAsync;
            this.workAreas = workAreas ?? MonitorWorkAreas;
            positionStore = new OrbPositionStore(positionPath);
            dockPosition = positionStore.Load();
            Title = "Vega";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
            Content = canvas;
            Closing += KeepWindow;
            PreviewKeyDown += OnPreviewKeyDown;

            dock.Children.Add(orb);
            // The ring and glow are decorative; only the sphere itself handles input.
            orbButton = MakeButton("Orbe de Vega", null, DockWidth * .55, DockHeight * .64,
                40, Brushes.Transparent, Brushes.Transparent, BrushOf("#183CB8DD"));
            AutomationProperties.SetHelpText(orbButton,
                "Pulsa para abrir o plegar la consulta. Arrastra o usa las flechas para mover el orbe. Pulsa Esc para ocultarlo.");
            Canvas.SetLeft(orbButton, DockWidth * .225);
            Canvas.SetTop(orbButton, DockHeight * .18);
            dock.Children.Add(orbButton);
            orbButton.Click += delegate { SetPanelOpen(panel.Visibility != Visibility.Visible, true); };
            orbButton.PreviewMouseLeftButtonDown += StartDrag;
            orbButton.PreviewMouseMove += MoveDrag;
            orbButton.PreviewMouseLeftButtonUp += EndDrag;
            orbButton.LostMouseCapture += delegate { CancelDrag(); };
            orbButton.IsMouseCapturedChanged += delegate { RefreshOrbInteraction(); };

            var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 23,
                Margin = new Thickness(0, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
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
            answer = new Border { Child = card, Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(0, 10, 0, 0), BorderBrush = PanelEdge,
                BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };

            var bar = new Grid();
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var field = new Grid();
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
            var watermark = Text(Placeholder, 15, Muted);
            watermark.Margin = new Thickness(9, 0, 9, 0);
            watermark.TextWrapping = TextWrapping.NoWrap;
            watermark.TextTrimming = TextTrimming.CharacterEllipsis;
            watermark.IsHitTestVisible = false;
            field.Children.Add(watermark);
            prompt.TextChanged += delegate { watermark.Visibility = prompt.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            bar.Children.Add(new Border { Child = field, Margin = new Thickness(0, 0, 8, 0), CornerRadius = new CornerRadius(11),
                Background = fieldBackground, BorderBrush = fieldEdge, BorderThickness = new Thickness(1) });

            send = MakeButton(SendLabel, sendIcon, 44, 44, 11, FocusColor, fieldEdge, BrushOf("#E0FBFF"));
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
            lower.Children.Add(bar);

            var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            cropScreen = MakeContextButton("Recortar pantalla", "M 7,3 V 17 H 21 M 3,7 H 17 V 21", () => SelectContext(false));
            selectScreenText = MakeContextButton("Seleccionar texto",
                "M 6,4 H 18 M 12,4 V 20 M 8,20 H 16 M 3,8 V 16 M 21,8 V 16", () => SelectContext(true));
            tools.Children.Add(cropScreen);
            tools.Children.Add(selectScreenText);
            lower.Children.Add(tools);

            var previewRow = new DockPanel();
            removeScreenContext = MakeButton("Quitar contexto adjunto", DrawIcon("M 6,6 L 18,18 M 18,6 L 6,18", 16, Ink),
                34, 34, 8, fieldBackground, fieldEdge, Hover);
            removeScreenContext.Margin = new Thickness(8, 0, 0, 0);
            removeScreenContext.Click += delegate { ClearScreenContext(); Keyboard.Focus(prompt); };
            DockPanel.SetDock(removeScreenContext, Dock.Right);
            previewRow.Children.Add(removeScreenContext);
            var previewCopy = new StackPanel();
            previewCopy.Children.Add(Text("Texto de pantalla", 12, FocusColor));
            contextQuote.LineHeight = 16;
            contextQuote.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            contextQuote.MaxHeight = 32;
            contextQuote.TextTrimming = TextTrimming.CharacterEllipsis;
            previewCopy.Children.Add(contextQuote);
            previewRow.Children.Add(previewCopy);
            contextPreview = new Border { Child = previewRow, Padding = new Thickness(8, 5, 6, 5),
                Margin = new Thickness(0, 5, 0, 0), CornerRadius = new CornerRadius(9), Background = fieldBackground,
                BorderBrush = fieldEdge, BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
            lower.Children.Add(contextPreview);
            contextError.Margin = new Thickness(0, 5, 0, 0);
            contextError.Visibility = Visibility.Collapsed;
            lower.Children.Add(contextError);
            lower.Children.Add(statusRow);
            lower.Children.Add(answer);

            const string pinLabel = "Fijar consulta";
            const string pinShape = "M 9,3 H 17 L 15,6 V 10 L 18,13 V 15 H 8 V 13 L 11,10 V 6 Z M 13,15 V 22";
            var pinIcon = DrawIcon(pinShape, 16, Muted);
            var pinnedIcon = DrawIcon(pinShape + " M 16,19 L 18,21 L 22,17", 16, FocusColor);
            pin = new ToggleButton();
            StyleButton(pin, pinLabel, pinIcon, 28, 23, 6, Brushes.Transparent, Brushes.Transparent, Hover);
            AutomationProperties.SetHelpText(pin, "Pausa el plegado automático hasta que cierres la consulta o quites la chincheta.");
            RoutedEventHandler pinChanged = delegate
            {
                bool pinned = pin.IsChecked == true;
                pin.Content = pinned ? pinnedIcon : pinIcon;
                pin.ToolTip = pinned ? "Desfijar consulta" : pinLabel;
                idleOrHoverSince = null;
                UpdateChatIdleTimer();
            };
            pin.Checked += pinChanged;
            pin.Unchecked += pinChanged;
            statusRow.Children.Add(pin);
            close = MakeButton("Cerrar (Esc)", DrawIcon("M 7,7 L 17,17 M 17,7 L 7,17", 14, Muted),
                28, 23, 6, Brushes.Transparent, Brushes.Transparent, Hover);
            close.Click += delegate { Dismiss(); };
            statusRow.Children.Add(close);
            var viewport = new ScrollViewer { Content = lower, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            panel = Glass(viewport, 19, new Thickness(14));
            AutomationProperties.SetName(panel, "Consulta a Vega");
            panel.Visibility = Visibility.Collapsed;
            panel.IsVisibleChanged += delegate { RefreshOrbInteraction(); };
            canvas.Children.Add(panel);
            canvas.Children.Add(dock);
            chatIdleTimer.Tick += delegate { SampleChatIdle(); };
            PreviewMouseMove += delegate { SampleChatIdle(); };
            MouseLeave += delegate { SampleChatIdle(); };
            PreviewMouseDown += delegate { NoteInteraction(); };
            PreviewMouseUp += delegate { NoteInteraction(); };
            PreviewMouseWheel += delegate { NoteInteraction(); };
            IsVisibleChanged += delegate
            {
                idleOrHoverSince = null;
                if (!IsVisible) autoFolded = false;
                UpdateChatIdleTimer();
            };
            SetState("idle", IdleLabel);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(OnDisplayMessage);
        }

        private IntPtr OnDisplayMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int DisplayChange = 0x007E, SettingChange = 0x001A, SetWorkArea = 0x002F;
            if (message == DisplayChange || (message == SettingChange && wParam.ToInt64() == SetWorkArea))
            {
                // Reflow after WPF and Windows have processed the display notification.
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (PresentationSource.FromVisual(this) == null) return;
                    CancelDrag();
                    Place();
                }));
            }
            return IntPtr.Zero;
        }

        private Rect[] MonitorWorkAreas()
        {
            var handle = new WindowInteropHelper(this).EnsureHandle();
            var source = HwndSource.FromHwnd(handle);
            return OrbPlacement.WorkAreas(source.CompositionTarget.TransformFromDevice);
        }

        public void InvokeFrom(Point tray)
        {
            if (pickingScreen) return;
            NoteInteraction();
            if (!IsVisible)
            {
                SetState("idle", IdleLabel);
                Place();
                Show();
            }
            Activate();
            Keyboard.Focus(panel.Visibility == Visibility.Visible ? (IInputElement)prompt : orbButton);
        }

        public void InvokeFromHotkey(Point tray)
        {
            if (pickingScreen) return;
            if (panel.Visibility != Visibility.Visible) SetPanelOpen(true, false);
            InvokeFrom(tray);
        }

        public void Dismiss()
        {
            Stop();
            CancelDrag();
            if (IsVisible) Hide();
            SetPanelOpen(false, false);
            ClearScreenContext();
            ClearContextError();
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
                    Place();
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
            SetPanelOpen(true, false);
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
            ClearScreenContext();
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

        private void NoteInteraction()
        {
            idleOrHoverSince = null;
            orb.NoteInteraction();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            NoteInteraction();
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (e.IsRepeat) return;
                if (request != null)
                {
                    Stop();
                    SetState("ready", "Respuesta detenida");
                }
                else Dismiss();
                return;
            }
            if (!orbButton.IsKeyboardFocusWithin && e.OriginalSource != orbButton) return;

            double step = (Keyboard.Modifiers & ModifierKeys.Shift) == 0 ? 12 : 40;
            Vector offset;
            switch (e.Key)
            {
                case Key.Left: offset = new Vector(-step, 0); break;
                case Key.Right: offset = new Vector(step, 0); break;
                case Key.Up: offset = new Vector(0, -step); break;
                case Key.Down: offset = new Vector(0, step); break;
                default: return;
            }
            e.Handled = true;
            var areas = workAreas();
            Rect work;
            var origin = DockOrigin(areas, out work);
            var moved = OrbPlacement.Step(origin, offset, work, areas, DockSize);
            if (moved != origin) MoveDock(moved, areas, true);
        }

        private void StartDrag(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            Keyboard.Focus(orbButton);
            if (!orbButton.CaptureMouse()) return;
            pointerStart = PointerPosition(e);
            Rect work;
            dragOrigin = DockOrigin(workAreas(), out work);
        }

        private void MoveDrag(object sender, MouseEventArgs e)
        {
            if (!pointerStart.HasValue) return;
            e.Handled = true;
            UpdateDrag(PointerPosition(e));
        }

        private void UpdateDrag(Point position)
        {
            Vector delta = position - pointerStart.Value;
            if (!dragging && delta.Length < DragThreshold) return;
            dragging = true;
            orbButton.Cursor = Cursors.SizeAll;
            MoveDock(dragOrigin + delta, workAreas(), false);
        }

        private void EndDrag(object sender, MouseButtonEventArgs e)
        {
            if (!pointerStart.HasValue) return;
            e.Handled = true;
            UpdateDrag(PointerPosition(e));
            bool click = !dragging && new Rect(orbButton.RenderSize).Contains(e.GetPosition(orbButton));
            CancelDrag();
            if (click) orbButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        private void CancelDrag()
        {
            if (dragging && dockPosition.HasValue) positionStore.Save(dockPosition.Value);
            pointerStart = null;
            dragging = false;
            orbButton.Cursor = Cursors.Hand;
            if (orbButton.IsMouseCaptured) orbButton.ReleaseMouseCapture();
        }

        private Point PointerPosition(MouseEventArgs e)
        {
            var target = PresentationSource.FromVisual(orbButton).CompositionTarget;
            return target.TransformFromDevice.Transform(orbButton.PointToScreen(e.GetPosition(orbButton)));
        }

        private void RefreshOrbInteraction()
        {
            orb.SetInteracting(panel.IsVisible || orbButton.IsMouseCaptured);
        }

        private void UpdateChatIdleTimer()
        {
            // On Show, the window's visibility notification can precede its children's.
            chatIdleTimer.IsEnabled = IsVisible && (autoFolded ||
                (panel.Visibility == Visibility.Visible && pin.IsChecked != true));
        }

        private void SampleChatIdle()
        {
            // Losing the pointer sample, entering Vega, or leaving the sphere breaks continuity.
            if (pin.IsChecked == true || !IsVisible || (!autoFolded && !panel.IsVisible) || IsMouseCaptureWithin ||
                pickingScreen || request != null || speech != null)
            {
                idleOrHoverSince = null;
                return;
            }

            Point? cursor = orb.CursorScreenPosition;
            if (!cursor.HasValue || (autoFolded ? !orb.ContainsSphere(cursor.Value) :
                new Rect(panel.RenderSize).Contains(panel.PointFromScreen(cursor.Value)) ||
                new Rect(dock.RenderSize).Contains(dock.PointFromScreen(cursor.Value))))
            {
                idleOrHoverSince = null;
                return;
            }

            long now = idleMilliseconds();
            if (!idleOrHoverSince.HasValue) idleOrHoverSince = now;
            if (now - idleOrHoverSince.Value >= (autoFolded ? RestoreAfterMs : FoldAfterMs))
                SetPanelOpen(autoFolded, false, autoFold: !autoFolded);
        }

        private void SetPanelOpen(bool open, bool focus, bool autoFold = false)
        {
            idleOrHoverSince = null;
            autoFolded = autoFold;
            panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open) pin.IsChecked = false;
            UpdateChatIdleTimer();
            AutomationProperties.SetItemStatus(orbButton, open ? "Consulta abierta" : "Consulta plegada");
            if (!IsVisible) return;
            Place();
            if (focus) Keyboard.Focus(open ? (IInputElement)prompt : orbButton);
        }

        private Point DockOrigin(Rect[] areas, out Rect work)
        {
            if (dockPosition.HasValue) return OrbPlacement.Fit(dockPosition.Value, areas, DockSize, out work);
            work = areas[0];
            return new Point(Math.Max(work.Left, work.Right - DockWidth - Edge),
                Math.Max(work.Top, work.Bottom - DockHeight - Edge));
        }

        private void MoveDock(Point origin, Rect[] areas, bool save)
        {
            Rect work;
            dockPosition = OrbPlacement.Fit(origin, areas, DockSize, out work);
            Place(dockPosition.Value, work);
            if (save) positionStore.Save(dockPosition.Value);
        }

        private void Place()
        {
            Rect work;
            var origin = DockOrigin(workAreas(), out work);
            if (dockPosition.HasValue && dockPosition.Value != origin)
            {
                dockPosition = origin;
                positionStore.Save(origin);
            }
            Place(origin, work);
        }

        private void Place(Point origin, Rect work)
        {
            var bounds = new Rect(origin, DockSize);
            Rect panelBounds = Rect.Empty;
            if (panel.Visibility == Visibility.Visible)
            {
                const double gap = 20;
                var ball = new Rect(origin.X + Canvas.GetLeft(orbButton), origin.Y + Canvas.GetTop(orbButton),
                    orbButton.Width, orbButton.Height);
                var center = new Point(ball.Left + ball.Width / 2, ball.Top + ball.Height / 2);
                panel.Width = Math.Max(1, Math.Min(344, work.Width - 2 * Edge));
                double left = ball.Left - work.Left - Edge - gap, right = work.Right - Edge - gap - ball.Right;
                double above = ball.Top - work.Top - Edge - gap, below = work.Bottom - Edge - gap - ball.Bottom;
                bool beside = Math.Max(left, right) >= panel.Width;
                panel.MaxHeight = Math.Max(1, beside ? work.Height - 2 * Edge : Math.Max(above, below));
                // Fix the answer viewport for the duration of a stream, including when a reader scrolls back.
                double suggestionSpace = suggestionPreview.Visibility == Visibility.Visible ? suggestionPreview.MaxHeight + 4 : 0;
                answerBody.Height = Math.Max(60, Math.Min(260, work.Height - 300 - suggestionSpace));
                if (IsVisible) panel.UpdateLayout();
                panel.Measure(new Size(panel.Width, panel.MaxHeight));
                var size = panel.DesiredSize;
                double x = beside ? (left >= right ? ball.Left - gap - size.Width : ball.Right + gap) : center.X - size.Width / 2;
                double y = beside ? center.Y - size.Height / 2 : (above >= below ? ball.Top - gap - size.Height : ball.Bottom + gap);
                panelBounds = new Rect(OrbPlacement.Clamp(x, work.Left + Edge, work.Right - Edge - size.Width),
                    OrbPlacement.Clamp(y, work.Top + Edge, work.Bottom - Edge - size.Height), size.Width, size.Height);
                bounds.Union(panelBounds);
            }
            Width = bounds.Width;
            Height = bounds.Height;
            Left = bounds.Left;
            Top = bounds.Top;
            Canvas.SetLeft(dock, origin.X - bounds.Left);
            Canvas.SetTop(dock, origin.Y - bounds.Top);
            if (!panelBounds.IsEmpty)
            {
                Canvas.SetLeft(panel, panelBounds.Left - bounds.Left);
                Canvas.SetTop(panel, panelBounds.Top - bounds.Top);
            }
        }

        private Button MakeContextButton(string name, string icon, Action click)
        {
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(DrawIcon(icon, 16, Ink));
            var text = Text(name, 12, Ink);
            text.Margin = new Thickness(6, 0, 0, 0);
            label.Children.Add(text);
            var button = MakeButton(name, label, 0, 34, 8, fieldBackground, fieldEdge, Hover);
            button.Margin = new Thickness(0, 0, 5, 3);
            button.Click += delegate { click(); };
            return button;
        }

        private async void SelectContext(bool selectText)
        {
            if (pickingScreen || request != null || speech != null) return;
            idleOrHoverSince = null;
            pickingScreen = keepScreenSelection = true;
            ClearContextError();
            UpdateContextControls();
            try
            {
                string reviewed = await pickScreen(this, selectText);
                if (keepScreenSelection && reviewed != null) SetScreenContext(reviewed);
            }
            catch (InvalidOperationException error)
            {
                if (keepScreenSelection)
                {
                    contextError.Text = error.Message;
                    contextError.Visibility = Visibility.Visible;
                    SetPanelOpen(true, false);
                }
            }
            finally
            {
                // PickAsync restores its owner before returning. Do not revive a dismissed overlay.
                if (!keepScreenSelection && IsVisible) Hide();
                pickingScreen = keepScreenSelection = false;
                UpdateContextControls();
                if (IsVisible && panel.Visibility == Visibility.Visible)
                {
                    Place();
                    Keyboard.Focus(prompt);
                }
            }
        }

        private void SetScreenContext(string text)
        {
            screenContext = text;
            contextQuote.Text = screenContext ?? "";
            contextPreview.Visibility = screenContext == null ? Visibility.Collapsed : Visibility.Visible;
            if (IsVisible && panel.Visibility == Visibility.Visible) Place();
        }

        private void ClearScreenContext()
        {
            keepScreenSelection = false;
            SetScreenContext(null);
        }

        private void ClearContextError()
        {
            contextError.Text = "";
            contextError.Visibility = Visibility.Collapsed;
        }

        private void UpdateContextControls()
        {
            send.IsEnabled = !pickingScreen;
            cropScreen.IsEnabled = selectScreenText.IsEnabled = removeScreenContext.IsEnabled =
                !pickingScreen && request == null && speech == null;
        }

        private void Submit()
        {
            if (pickingScreen) return;
            string text = prompt.Text;
            if (string.IsNullOrWhiteSpace(text)) { Keyboard.Focus(prompt); return; }
            var settings = ReadSettings();
            string memory;
            if (MemoryCommand.TryRead(text, lastAssistantName, out memory))
            {
                if (screenContext != null) ClearScreenContext();
                ConfirmMemory(memory);
            }
            else
                Search(text.Trim(), settings);
        }

        private void ConfirmMemory(string text, bool suggested = false)
        {
            if (suggested)
            {
                suggestedMemory.Text = text;
                suggestionPreview.Visibility = memoryConfirmation.Visibility = Visibility.Visible;
                suggestionPreview.ScrollToTop();
                SetPanelOpen(true, false);
                return;
            }

            ClearPrompt();
            Stop();
            string problem = MemoryResolutionWindow.LengthProblem(text);
            if (problem != null)
            {
                BeginAnswer("");
                SetState("ready", "Recuerdo no guardado");
                ShowNotice(problem);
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
            var submitted = lastChatSettings;
            if (accepted && suggested) accepted = CanSuggest(submitted, ReadSettings());
            string outcome = "No se guardó ningún recuerdo.";
            string state = "Recuerdo no guardado";
            if (accepted)
            {
                try
                {
                    if (MemoryResolutionWindow.Save(this, memoryStore(), text,
                        stillAccepted: () => IsVisible && (!suggested || CanSuggest(submitted, ReadSettings()))))
                    {
                        outcome = "Recuerdo guardado en este equipo.";
                        state = "Recuerdo guardado";
                    }
                }
                catch (Exception error)
                {
                    if (!MemoryStore.IsStorageError(error) && !(error is ArgumentException || error is InvalidOperationException)) throw;
                    outcome = error is InvalidOperationException && error.Message == MemoryResolutionWindow.StaleMessage
                        ? error.Message : "No se pudo guardar el recuerdo. Revisa el acceso o el espacio para recuerdos.";
                }
            }
            if (!suggested) SetState("ready", state);
            Place();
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
            SetPanelOpen(true, false);
        }

        private async void Search(string text, ChatSettings settings)
        {
            string reviewedText = screenContext;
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
                // A reply may quote the capture. Keep both sides of this turn out of memory.
                if (reviewedText != null) ClearScreenContext();
                savePendingTurn = reviewedText == null && settings.SaveHistory;
                suggestPendingTurn = reviewedText == null && settings.SuggestMemories;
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
                            bool hasMatches = matches != null && matches.Length != 0;
                            if (current == null ? hasMatches : EngineChanged(settings, current))
                                throw new InvalidOperationException("La configuración cambió o no se pudo leer. Revisa el modelo activo e inténtalo de nuevo.");
                            if (hasMatches && current.AutoSearch &&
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
                        })), pending.Token, conversation.Snapshot(), personalMemories, reviewedText);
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
                    if (reviewedText == null) conversation.Add(text, reply, threadId);
                    replay.Visibility = Visibility.Visible;
                    if (propose && CanSuggest(settings, current)) ConfirmMemory(text, suggested: true);
                    else Place();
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
            SetPanelOpen(true, false);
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
            idleOrHoverSince = null;
            orb.SetState(name);
            status.Text = label.ToUpperInvariant();
            bool busy = name == "thinking" || name == "speaking";
            send.Content = busy ? stopIcon : sendIcon;
            send.ToolTip = busy ? StopLabel : SendLabel;
            AutomationProperties.SetName(send, busy ? StopLabel : SendLabel);
            replay.IsEnabled = name != "speaking";
            UpdateContextControls();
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
                Background = Gradient("#F2253449", "#F7111827", "#F7111827"), BorderBrush = PanelEdge, BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 10, Direction = 270, Color = ColorOf("#030510"), Opacity = .46 } };
        }

        private static Button MakeMemoryButton(string name)
        {
            return MakeButton(name, Text(name, 12, Ink), 0, 44, 9, Brushes.Transparent, PanelEdge, Hover);
        }

        private static Button MakeButton(string name, object icon, double width, double height, double radius,
            Brush background, Brush edge, Brush hover)
        {
            var button = new Button();
            StyleButton(button, name, icon, width, height, radius, background, edge, hover);
            return button;
        }

        private static void StyleButton(ButtonBase button, string name, object icon, double width, double height, double radius,
            Brush background, Brush edge, Brush hover)
        {
            button.Content = icon;
            button.Height = height;
            button.Cursor = Cursors.Hand;
            button.ToolTip = name;
            button.FocusVisualStyle = null;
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
            var template = new ControlTemplate(button.GetType()) { VisualTree = frame };
            template.Triggers.Add(Trigger(UIElement.IsMouseOverProperty, true, Border.BackgroundProperty, hover));
            if (button is ToggleButton)
                template.Triggers.Add(Trigger(ToggleButton.IsCheckedProperty, true, Border.BackgroundProperty, hover));
            template.Triggers.Add(Trigger(UIElement.IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, FocusColor));
            template.Triggers.Add(Trigger(UIElement.IsEnabledProperty, false, UIElement.OpacityProperty, .55));
            button.Template = template;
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
