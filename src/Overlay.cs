using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml;
using IOException = System.IO.IOException;

namespace Vega
{
    internal sealed partial class Overlay : Window
    {
        private const string Placeholder = "Escríbele a Vega…";
        private const string IdleLabel = "Lista para responder";
        private const string SendLabel = "Enviar pregunta";
        private const string StopLabel = "Detener";
        private const double Edge = 12;
        private const double DockWidth = 136;
        private const double DockHeight = DockWidth * 730 / 848;
        private const double OrbPanelGap = 14; // Extra layout clearance for the halo outside the orb hit box.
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
        private readonly Border panel;
        private readonly Grid panelFrame = new Grid { Visibility = Visibility.Collapsed };
        private readonly PanelSizeStore panelSizeStore;
        private readonly TextBlock panelSizeWarning = Text("⚠", 15, Ink);
        private Size? preferredPanelSize;
        private Rect panelScreenBounds, placedPanelBounds = Rect.Empty, placedPanelWork;
        private Point placedPanelOrb;
        private PanelResize panelResize;
        private Border resizeGrip;
        private readonly ToggleButton pin;
        private readonly Brush fieldBackground = BrushOf("#BD0C1525");
        private readonly Brush fieldEdge = BrushOf("#609EBAEB");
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
        private readonly TextBlock status = Text("", 12, BrushOf("#D3E6F4"));
        private readonly TextBox prompt = new TextBox();
        private readonly Button send, dictate, maximize;
        private readonly Viewbox sendIcon = DrawIcon("M 12,19 L 12,5 M 6,11 L 12,5 L 18,11", 18, BrushOf("#102238"));
        private readonly Viewbox stopIcon = DrawIcon("M 6,6 H 18 V 18 H 6 Z", 18, BrushOf("#102238"));
        private readonly ScrollViewer answerBody;
        private LuzEntry activeEntry;
        private LuzEntry readingEntry;
        private readonly WrapPanel memoryConfirmation = new WrapPanel { Visibility = Visibility.Collapsed };
        private readonly TextBlock suggestedMemory = Text("", 14, Ink);
        private readonly ScrollViewer suggestionPreview;
        private readonly Button rejectMemory;
        private bool suggestingMemory, maximized;
        private readonly Func<MemoryStore> memoryStore;
        private readonly Action<string> copyText;
        private readonly LocalChat chat = new LocalChat();
        private Conversation conversation = new Conversation();
        private HistoryStore historyStore;
        private Guid? appendTarget;
        private bool savePendingTurn;
        private bool suggestPendingTurn;
        private long searchRevision;
        private ChatSettings lastChatSettings;
        private string lastAssistantName;
        private CancellationTokenSource request;
        private SpeechSynthesizer speech;

        public Overlay() : this(null, positionPath: OrbPositionStore.CurrentUserPath(),
            panelSizePath: PanelSizeStore.CurrentUserPath()) { }

        internal Overlay(HistoryStore historyStore, Func<MemoryStore> memoryStore = null,
            Func<Window, bool, Task<string>> pickScreen = null, Func<Rect[]> workAreas = null, string positionPath = null,
            Func<Point?> cursorScreenPosition = null, Func<long> idleMilliseconds = null, string panelSizePath = null,
            Action<string> copyText = null, Func<CancellationToken, DictationSession> createDictation = null)
        {
            this.copyText = copyText ?? Clipboard.SetText;
            this.createDictation = createDictation ?? (token => new DictationSession(new WhisperTranscriber(), token));
            dictationTimer.Tick += delegate { PollDictation(); };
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
            panelSizeStore = new PanelSizeStore(panelSizePath);
            preferredPanelSize = panelSizeStore.Load();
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

            var header = BuildLuzHeader(out pin, out maximize);
            answerBody = BuildLuzConversation();
            suggestionPreview = BuildLuzMemoryReview(out rejectMemory);
            var composer = BuildLuzComposer(out send, out dictate, out cropScreen, out selectScreenText,
                out contextPreview, out removeScreenContext);
            panel = BuildLuzPanel(header, composer);
            AutomationProperties.SetName(panel, "Consulta a Vega");
            panel.Visibility = Visibility.Collapsed;
            panel.IsVisibleChanged += delegate { RefreshOrbInteraction(); };
            panelFrame.Children.Add(panel);
            PanelResize.AddGrips(panelFrame, WireResizeGrip);
            canvas.Children.Add(panelFrame);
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
                if (!IsVisible)
                {
                    CancelDictation();
                    ClearDictationStatus();
                    EndPanelResize();
                    autoFolded = false;
                }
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
                    EndPanelResize();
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
            Keyboard.Focus(panel.Visibility == Visibility.Visible ? ChatInput : orbButton);
        }

        public void InvokeFromHotkey(Point tray)
        {
            if (pickingScreen) return;
            if (panel.Visibility != Visibility.Visible) SetPanelOpen(true, false);
            InvokeFrom(tray);
        }

        public void Dismiss()
        {
            EndMessageEdit(false);
            Stop();
            CancelDrag();
            if (IsVisible) Hide();
            SetPanelOpen(false, false);
            SetMaximized(false);
            ClearScreenContext();
            ClearContextError();
            ClearTransientEntry();
            SetState("idle", IdleLabel);
        }

        public void NewConversation()
        {
            Dismiss();
            ClearConversation();
        }

        public void SettingsSaved(ChatSettings previous, ChatSettings saved)
        {
            if (!SameRetrySettings(previous ?? lastChatSettings, saved))
            {
                CancelDictation();
                retrySettingsRevision++;
                ForgetRetry();
            }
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
            for (int i = 0; i < thread.Turns.Length; i++)
            {
                var turn = thread.Turns[i];
                BeginEntry(turn.Item1, null);
                activeEntry.AppendReply(turn.Item2);
                activeEntry.FinishReply();
                CompleteEntry(retain: true);
                if (i == thread.Turns.Length - 1)
                    TrackLatestReply(turn.Item1, conversation.Copy(), id, settings.SaveHistory ? thread.LastTurnId : null);
                conversation.Add(turn.Item1, turn.Item2, id);
            }
            answerBody.ScrollToEnd();
            lastChatSettings = settings;
            appendTarget = id;
            SetPanelOpen(true, false);
            return null;
        }

        internal bool DeleteThread(Guid id)
        {
            bool deleted = History.DeleteThread(id);
            if (deleted) searchRevision++;
            if (appendTarget == id || conversation.ContainsThread(id) ||
                (latestReply != null && (latestReply.Versions.ThreadId == id ||
                    latestReply.Versions.Before.ContainsThread(id)))) NewConversation();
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
            if (latestReply != null) latestReply.Versions.WritableTurnId = null;
        }

        private void ClearConversation()
        {
            ForgetRetry();
            EndMessageEdit(false);
            DetachHistory();
            FreezeLatestReply();
            conversation.Clear();
            lastChatSettings = null;
            ClearScreenContext();
            ClearPrompt();
            threadView.Children.Clear();
            activeEntry = null;
            emptyConversation.Visibility = Visibility.Visible;
            answerBody.ScrollToTop();
        }

        private void ClearPrompt()
        {
            // Clear both the draft and Undo/Redo so private or previous-thread text cannot return.
            prompt.IsUndoEnabled = false;
            prompt.Clear();
            prompt.IsUndoEnabled = true;
            ClearDictationStatus();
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
            if (e.Key == Key.F8 && panel.IsVisible && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                if (!e.IsRepeat) ToggleDictation();
                return;
            }
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (e.IsRepeat) return;
                if (DictationActive)
                {
                    CancelDictation();
                    ShowDictationStatus("Dictado cancelado.");
                }
                else if (request != null)
                {
                    Stop();
                    SetState("ready", "Respuesta detenida");
                }
                else if (messageEditor != null) EndMessageEdit(true);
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

        private void WireResizeGrip(Border grip, int horizontal, int vertical)
        {
            grip.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (e.ClickCount == 2)
                {
                    EndPanelResize();
                    preferredPanelSize = null;
                    placedPanelBounds = Rect.Empty;
                    ShowPanelSizeResult(panelSizeStore.TryReset());
                    Place();
                    return;
                }
                Point? pointer = ResizePointer();
                if (!pointer.HasValue || !grip.CaptureMouse()) return;
                resizeGrip = grip;
                panelResize = new PanelResize(panelScreenBounds, pointer.Value, placedPanelWork, BallBounds(placedPanelOrb),
                    horizontal, vertical, Edge, OrbPanelGap);
            };
            grip.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (resizeGrip != grip) return;
                e.Handled = true;
                UpdatePanelResize();
            };
            grip.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (resizeGrip != grip) return;
                e.Handled = true;
                UpdatePanelResize();
                Rect start = panelResize.Start, result = panelResize.Bounds;
                if (result != start)
                {
                    // A clamped axis that was not resized keeps its larger preference.
                    Size previous = preferredPanelSize ?? start.Size;
                    preferredPanelSize = PanelResize.NormalizePreference(new Size(
                        result.Width == start.Width ? previous.Width : result.Width,
                        result.Height == start.Height ? previous.Height : result.Height));
                    // An adaptive panel can start below the minimum; fit that first saved size as on restore.
                    placedPanelBounds = PanelResize.NormalizePreference(result.Size) == result.Size ? result : Rect.Empty;
                    ShowPanelSizeResult(panelSizeStore.TrySave(preferredPanelSize.Value));
                }
                EndPanelResize();
                Place();
            };
            grip.LostMouseCapture += delegate
            {
                if (resizeGrip != grip) return;
                EndPanelResize();
                if (IsVisible) Place();
            };
        }

        private void ShowPanelSizeResult(bool saved)
        {
            panelSizeWarning.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
            if (saved) return;

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!panelSizeWarning.IsVisible) return;
                panelSizeWarning.BringIntoView();
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(panelSizeWarning);
                if (peer != null) peer.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
            }));
        }

        private Point? ResizePointer()
        {
            Point? position = orb.CursorScreenPosition;
            return position.HasValue ? PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(position.Value) : (Point?)null;
        }

        private void UpdatePanelResize()
        {
            Point? position = ResizePointer();
            if (!position.HasValue) return;
            Rect previous = panelResize.Bounds;
            panelResize.Move(position.Value);
            if (panelResize.Bounds != previous) Place(placedPanelOrb, placedPanelWork);
        }

        private void EndPanelResize()
        {
            var grip = resizeGrip;
            resizeGrip = null;
            panelResize = null;
            if (grip != null && grip.IsMouseCaptured) grip.ReleaseMouseCapture();
        }

        private Rect BallBounds(Point origin)
        {
            return new Rect(origin.X + Canvas.GetLeft(orbButton), origin.Y + Canvas.GetTop(orbButton),
                orbButton.Width, orbButton.Height);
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
                pickingScreen || request != null || speech != null || DictationActive)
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
            if (!open)
            {
                CancelDictation();
                ClearDictationStatus();
                EndPanelResize();
            }
            panelFrame.Visibility = panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open) pin.IsChecked = false;
            UpdateChatIdleTimer();
            AutomationProperties.SetItemStatus(orbButton, open ? "Consulta abierta" : "Consulta plegada");
            if (!IsVisible) return;
            Place();
            if (focus) Keyboard.Focus(open ? ChatInput : orbButton);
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
            if (origin != placedPanelOrb || work != placedPanelWork)
            {
                EndPanelResize();
                placedPanelBounds = Rect.Empty;
                placedPanelOrb = origin;
                placedPanelWork = work;
            }
            var bounds = new Rect(origin, DockSize);
            Rect panelBounds = Rect.Empty;
            if (panel.Visibility == Visibility.Visible)
            {
                var ball = BallBounds(origin);
                if (panelResize != null)
                    panelBounds = panelResize.Bounds;
                else if (maximized)
                    panelBounds = PanelResize.Place(work.Size, work, ball, Edge, OrbPanelGap);
                else if (preferredPanelSize.HasValue)
                {
                    if (placedPanelBounds.IsEmpty)
                        placedPanelBounds = PanelResize.Place(preferredPanelSize.Value, work, ball, Edge, OrbPanelGap);
                    panelBounds = placedPanelBounds;
                }
                if (panelBounds.IsEmpty)
                    panelBounds = PanelResize.Place(new Size(840, 724), work, ball, Edge, OrbPanelGap);
                SizeLuzPanel(panelBounds.Size);
                bounds.Union(panelBounds);
            }
            Width = bounds.Width;
            Height = bounds.Height;
            Left = bounds.Left;
            Top = bounds.Top;
            Canvas.SetLeft(dock, origin.X - bounds.Left);
            Canvas.SetTop(dock, origin.Y - bounds.Top);
            panelScreenBounds = panelBounds;
            if (!panelBounds.IsEmpty)
            {
                panelFrame.Width = panelBounds.Width;
                panelFrame.Height = panelBounds.Height;
                Canvas.SetLeft(panelFrame, panelBounds.Left - bounds.Left);
                Canvas.SetTop(panelFrame, panelBounds.Top - bounds.Top);
            }
        }

        private void SetMaximized(bool value)
        {
            if (maximized == value) return;
            EndPanelResize();
            maximized = value;
            string label = value ? "Restaurar tamaño" : "Maximizar";
            SetButtonLabel(maximize, label);
            maximize.Content = DrawIcon(value ? "M 8,5 H 19 V 16 M 5,8 H 16 V 19 H 5 Z" :
                "M 5,5 H 19 V 19 H 5 Z", 17, Muted);
            foreach (UIElement element in panelFrame.Children)
                if (element != panel) element.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            if (IsVisible) Place();
        }

        private async void SelectContext(bool selectText)
        {
            if (!CanChangeComposerContext || DictationActive) return;
            idleOrHoverSince = null;
            pickingScreen = keepScreenSelection = true;
            ClearContextError();
            UpdateContextControls();
            UpdateReplyControls();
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
                UpdateReplyControls();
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

        private bool CanChangeComposerContext
        {
            get { return messageEditor == null && !pickingScreen && request == null && speech == null; }
        }

        private void UpdateContextControls()
        {
            bool available = messageEditor == null && !pickingScreen && !DictationActive;
            if (retryEntry != null) retryEntry.Retry.IsEnabled = available && request == null;
            send.IsEnabled = available && (request != null || speech != null || !string.IsNullOrWhiteSpace(prompt.Text));
            cropScreen.IsEnabled = selectScreenText.IsEnabled = removeScreenContext.IsEnabled =
                CanChangeComposerContext && !DictationActive;
            UpdateDictationButton();
        }

        private void Submit()
        {
            if (messageEditor != null || pickingScreen || DictationActive) return;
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
                suggestingMemory = true;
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
                BeginEntry("", null);
                SetState("ready", "Recuerdo no guardado");
                ShowNotice(problem);
                return;
            }
            BeginEntry("", null);
            suggestingMemory = false;
            suggestedMemory.Text = text;
            suggestionPreview.Visibility = memoryConfirmation.Visibility = Visibility.Visible;
            SetState("ready", "¿Guardar este recuerdo?");
            answerBody.ScrollToEnd();
            Keyboard.Focus(rejectMemory);
        }

        private void CompleteMemory(bool accepted)
        {
            if (!IsVisible || memoryConfirmation.Visibility != Visibility.Visible) return;
            CancelDictation();
            bool suggested = suggestingMemory;
            string text = suggestedMemory.Text;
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
            suggestionPreview.Visibility = Visibility.Collapsed;
            suggestedMemory.Text = "";
            suggestingMemory = false;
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

        private void BeginEntry(string text, DateTime? time)
        {
            ClearTransientEntry();
            activeEntry = new LuzEntry(text, time, copyText, RegenerateReply, SelectReply, BeginMessageEdit, RetryFailedTurn);
            activeEntry.Read.Click += delegate(object sender, RoutedEventArgs e)
            {
                var entry = (LuzEntry)((Button)sender).Tag;
                if (request != null || DictationActive) return;
                if (readingEntry == entry) FinishSpeech();
                else Speak(entry);
            };
            threadView.Children.Add(activeEntry.View);
            emptyConversation.Visibility = Visibility.Collapsed;
            answerBody.ScrollToEnd();
            SetPanelOpen(true, false);
        }

        private void CompleteEntry(bool retain)
        {
            activeEntry.Retain = retain;
            activeEntry.Read.Visibility = Visibility.Visible;
        }

        private void ClearTransientEntry()
        {
            ForgetRetry();
            if (activeEntry != null && !activeEntry.Retain)
            {
                threadView.Children.Remove(activeEntry.View);
                emptyConversation.Visibility = threadView.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            activeEntry = null;
        }

        private async void Search(string text, ChatSettings settings, LuzEntry regeneration = null,
            bool editing = false, bool retryingFailure = false)
        {
            bool replacement = regeneration != null;
            string reviewedText = replacement || retryingFailure ? null : screenContext;
            Stop();
            if (settings == null)
            {
                BeginEntry("", null);
                ShowIssue("No se pudo leer la configuración. Revisa el archivo de configuración y vuelve a intentarlo.");
                return;
            }
            if (EngineChanged(lastChatSettings, settings)) ClearConversation();
            if (!settings.SaveHistory && WasSaving(lastChatSettings)) DetachHistory();
            lastChatSettings = settings;
            if (replacement)
            {
                ClearTransientEntry();
                activeEntry = regeneration;
                activeEntry.Notice.Visibility = Visibility.Collapsed;
            }
            else if (retryingFailure) activeEntry.RestartReply();
            else BeginEntry(text, DateTime.Now);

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
                var alternative = replacement ? new StringBuilder() : null;
                request = pending;
                regeneratingReply = replacement;
                if (!replacement)
                {
                    FreezeLatestReply();
                    if (!retryingFailure)
                    {
                        ClearPrompt();
                        Keyboard.Focus(prompt);
                    }
                    activeEntry.ScreenSource.Visibility = reviewedText == null ? Visibility.Collapsed : Visibility.Visible;
                    // A reply may quote the capture. Keep both sides of this turn out of memory.
                    if (reviewedText != null) ClearScreenContext();
                    savePendingTurn = reviewedText == null && settings.SaveHistory;
                    suggestPendingTurn = reviewedText == null && settings.SuggestMemories;
                }
                SetState("thinking", "Generando respuesta…");
                string failure = null;
                bool providerStarted = false, providerFailed = false;
                long settingsRevision = retrySettingsRevision;
                try
                {
                    // Retrieval could return this same saved answer, including a truncated excerpt.
                    // Regeneration and editing use the conversation before the question instead.
                    if (!replacement && settings.AutoSearch && text.Length <= 500)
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
                            if (retryingFailure && (settingsRevision != retrySettingsRevision || !SameRetrySettings(settings, current)))
                                throw new InvalidOperationException(StaleRetrySettings);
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
                    providerStarted = true;
                    await chat.StreamAsync(settings.Provider.ToString(), settings.ModelId, settings.SystemPrompt, text,
                        delta => Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!IsVisible || !ReferenceEquals(request, pending)) return;
                            if (activeEntry.Waiting.Visibility == Visibility.Visible)
                            {
                                activeEntry.Waiting.Visibility = Visibility.Collapsed;
                                SetLuzStatus("Respondiendo…", "#EBBDFF");
                            }
                            if (replacement) alternative.Append(delta);
                            else activeEntry.AppendReply(delta);
                        })), pending.Token, (replacement ? regeneration.Versions.Before : conversation).Snapshot(), personalMemories, reviewedText);
                }
                catch (OperationCanceledException)
                {
                    if (!pending.IsCancellationRequested)
                    {
                        providerFailed = providerStarted;
                        failure = "La respuesta local se interrumpió. Inténtalo de nuevo.";
                    }
                }
                catch (InvalidOperationException error)
                {
                    providerFailed = providerStarted;
                    failure = error.Message;
                }

                // Queue completion after any deltas already posted, even on a synchronous failure.
                await Dispatcher.InvokeAsync(delegate
                {
                    if (!IsVisible || !ReferenceEquals(request, pending)) return;
                    request = null;
                    regeneratingReply = false;
                    if (replacement)
                    {
                        string answer = alternative.ToString();
                        if (failure == null && string.IsNullOrWhiteSpace(answer)) failure = EmptyReplyNotice;
                        if (failure != null)
                        {
                            ShowIssue(editing ? "No se pudo generar una respuesta para la edición. Se conservó el intercambio original." : failure);
                            return;
                        }
                        var settingsNow = ReadSettings();
                        bool applied = editing ? ApplyMessageEdit(regeneration, settingsNow, text, answer)
                            : ApplyReplyVersion(regeneration, settingsNow, regeneration.Versions.Count, answer);
                        if (applied)
                            Speak(regeneration);
                        else SetState("ready", "Respuesta disponible");
                        return;
                    }
                    bool shouldSave = savePendingTurn;
                    bool couldSuggest = suggestPendingTurn;
                    savePendingTurn = suggestPendingTurn = false;
                    activeEntry.FinishReply();
                    string reply = activeEntry.RawReply;
                    bool empty = failure == null && string.IsNullOrWhiteSpace(reply);
                    if (failure != null || empty)
                    {
                        if (reviewedText == null && (providerFailed || empty) && !retryingFailure &&
                            settingsRevision == retrySettingsRevision && SameRetrySettings(settings, ReadSettings()))
                            OfferRetry(settings);
                        ShowIssue(failure ?? EmptyReplyNotice);
                        return;
                    }
                    bool propose = couldSuggest && MemoryCommand.IsSuggestion(text);
                    var current = shouldSave || propose ? ReadSettings() : null;
                    long? turnId = null;
                    Guid? threadId = shouldSave ? SaveTurn(settings, current, text, reply, out turnId) : null;
                    if (reviewedText == null)
                    {
                        TrackLatestReply(text, conversation.Copy(), threadId, turnId);
                        conversation.Add(text, reply, threadId);
                    }
                    CompleteEntry(retain: reviewedText == null);
                    if (propose && CanSuggest(settings, current)) ConfirmMemory(text, suggested: true);
                    else Place();
                    Speak(activeEntry);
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

        private Guid? SaveTurn(ChatSettings submitted, ChatSettings current, string question, string reply, out long? turnId)
        {
            turnId = null;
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
                {
                    long createdTurnId;
                    appendTarget = History.CreateThread(submitted.Provider, submitted.ModelId, question, reply, out createdTurnId);
                    turnId = createdTurnId;
                }
                else if (!History.AppendTurn(appendTarget.Value, question, reply, out turnId))
                {
                    DetachHistory();
                    ShowNotice("No se guardó este intercambio: el hilo ya no está en el historial.");
                }
                return appendTarget;
            }
            catch (Exception error)
            {
                if (!IsHistoryError(error)) throw;
                turnId = null;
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

        private void ShowNotice(string message, LuzEntry entry = null)
        {
            entry = entry ?? activeEntry;
            entry.Notice.Text = message;
            entry.Notice.Visibility = Visibility.Visible;
            Announce(entry.Notice);
        }

        private void SetState(string name, string label)
        {
            idleOrHoverSince = null;
            orb.SetState(name);
            SetLuzStatus(label, name == "thinking" ? "#C3AEFF" : name == "speaking" ? "#EBBDFF" : "#A2EDFA");
            bool busy = name == "thinking" || name == "speaking";
            send.Content = busy ? stopIcon : sendIcon;
            SetButtonLabel(send, busy ? StopLabel : SendLabel);
            if (activeEntry != null)
                activeEntry.Waiting.Visibility = name == "thinking" ? Visibility.Visible : Visibility.Collapsed;
            UpdateReplyControls();
            UpdateContextControls();
        }

        private void Stop()
        {
            ClearMemoryConfirmation();
            var previous = request;
            request = null;
            savePendingTurn = suggestPendingTurn = false;
            if (previous != null)
            {
                previous.Cancel();
                if (!regeneratingReply) activeEntry.FinishReply();
                regeneratingReply = false;
            }
            ReleaseVoice();
        }

        private void ReleaseVoice()
        {
            if (readingEntry != null)
            {
                readingEntry.SetReading(false);
                readingEntry = null;
            }
            var previous = speech;
            speech = null;
            if (previous == null) return;
            previous.SpeakCompleted -= VoiceCompleted;
            // Disposing the synthesizer also aborts its pending speech.
            previous.Dispose();
        }

        private void Speak(LuzEntry entry)
        {
            ReleaseVoice();
            if (TryVoice(entry.RawReply))
            {
                readingEntry = entry;
                entry.SetReading(true);
                SetState("speaking", "Reproduciendo respuesta");
            }
            else FinishSpeech();
        }

        private bool TryVoice(string reply)
        {
            try
            {
                speech = new SpeechSynthesizer();
                foreach (var voice in speech.GetInstalledVoices())
                {
                    if (!voice.Enabled || voice.VoiceInfo.Culture.TwoLetterISOLanguageName != "es") continue;
                    speech.SelectVoice(voice.VoiceInfo.Name);
                    speech.SpeakCompleted += VoiceCompleted;
                    speech.SpeakAsync(reply);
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
            SetButtonLabel(button, name);
            button.FocusVisualStyle = null;
            if (width > 0) button.Width = width;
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
