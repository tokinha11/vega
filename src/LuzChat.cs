using System;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Vega
{
    internal sealed partial class Overlay
    {
        private static readonly Brush LuzRule = BrushOf("#29ADBCE4");
        private static readonly Brush LuzEdge = BrushOf("#5EAEBCE4");
        private readonly Grid luzLayout = new Grid();
        private readonly Grid titlebar = new Grid();
        private readonly Border statusLamp = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), IsHitTestVisible = false };
        private readonly StackPanel threadView = new StackPanel();
        private readonly TextBlock emptyConversation = Text("Empieza una conversación con Vega.", 14, Muted);
        private readonly TextBlock dictationStatus = Text("", 12, Muted);
        private Border statusPill, composerFrame;
        private StackPanel titleControls;
        private Viewbox wordmark;
        private StackPanel thread;

        private Border BuildLuzHeader(out ToggleButton pinButton, out Button maximizeButton)
        {
            titlebar.ColumnDefinitions.Add(new ColumnDefinition());
            titlebar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titlebar.ColumnDefinitions.Add(new ColumnDefinition());
            titlebar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            titlebar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            wordmark = VegaMark(true);
            wordmark.HorizontalAlignment = HorizontalAlignment.Left;
            wordmark.Margin = new Thickness(5, 0, 0, 0);
            AutomationProperties.SetName(wordmark, "Vega");
            titlebar.Children.Add(wordmark);

            var state = new DockPanel();
            state.Children.Add(statusLamp);
            panelSizeWarning.Margin = new Thickness(6, 0, 0, 0);
            panelSizeWarning.Visibility = Visibility.Collapsed;
            panelSizeWarning.Focusable = true;
            const string sizeWarning = "No se pudo guardar el cambio de tamaño. Solo se aplicó en esta sesión.";
            panelSizeWarning.ToolTip = sizeWarning;
            ToolTipService.SetShowsToolTipOnKeyboardFocus(panelSizeWarning, true);
            AutomationProperties.SetName(panelSizeWarning, sizeWarning);
            AutomationProperties.SetLiveSetting(panelSizeWarning, AutomationLiveSetting.Polite);
            DockPanel.SetDock(panelSizeWarning, Dock.Right);
            state.Children.Add(panelSizeWarning);
            status.Padding = new Thickness(1, 0, 2, 0);
            AutomationProperties.SetAutomationId(status, "VegaStatus");
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            state.Children.Add(status);
            statusPill = new Border { Child = state, Background = BrushOf("#62091422"), BorderBrush = LuzRule,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 4, 10, 4),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            titlebar.Children.Add(statusPill);

            const string pinLabel = "Fijar consulta";
            const string pinShape = "M 15.5,3.5 L 20.5,8.5 L 17.9,9.2 L 14.9,12.2 L 14.8,15.3 L 13.4,16.7 L 7.3,10.6 L 8.7,9.2 L 11.8,9.1 L 14.8,6.1 Z M 10.4,13.6 L 4.5,19.5";
            var pinIcon = DrawIcon(pinShape, 17, Muted);
            var pinnedIcon = DrawIcon(pinShape, 17, FocusColor);
            var toggle = new ToggleButton();
            StyleButton(toggle, pinLabel, pinIcon, 42, 42, 9, Brushes.Transparent, Brushes.Transparent, Hover);
            AutomationProperties.SetHelpText(toggle, "Pausa el plegado automático hasta que cierres la consulta o quites la chincheta.");
            RoutedEventHandler pinChanged = delegate
            {
                bool pinned = toggle.IsChecked == true;
                toggle.Content = pinned ? pinnedIcon : pinIcon;
                toggle.ToolTip = pinned ? "Desfijar consulta" : pinLabel;
                panel.BorderBrush = pinned ? BrushOf("#A19ADBEC") : LuzEdge;
                idleOrHoverSince = null;
                UpdateChatIdleTimer();
            };
            toggle.Checked += pinChanged;
            toggle.Unchecked += pinChanged;
            pinButton = toggle;
            var minimize = HeaderButton("Minimizar al orbe", "M 5,12 H 19", () => SetPanelOpen(false, true, autoFold: false));
            maximizeButton = HeaderButton("Maximizar", "M 5,5 H 19 V 19 H 5 Z", () => SetMaximized(!maximized));
            var close = HeaderButton("Cerrar (Esc)", "M 6,6 L 18,18 M 18,6 L 6,18", Dismiss, BrushOf("#843F55"));
            titleControls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            titleControls.Children.Add(toggle);
            titleControls.Children.Add(new Border { Width = 1, Height = 20, Margin = new Thickness(3, 0, 3, 0),
                Background = LuzRule, VerticalAlignment = VerticalAlignment.Center });
            titleControls.Children.Add(minimize);
            titleControls.Children.Add(maximizeButton);
            titleControls.Children.Add(close);
            titlebar.Children.Add(titleControls);
            return new Border { Child = titlebar, Background = BrushOf("#09C1D9FF"), BorderBrush = LuzRule,
                BorderThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(18, 18, 0, 0) };
        }

        private static Button HeaderButton(string name, string icon, Action click, Brush hover = null)
        {
            var button = MakeButton(name, DrawIcon(icon, 17, Muted), 42, 42, 9,
                Brushes.Transparent, Brushes.Transparent, hover ?? Hover);
            button.Click += delegate { click(); };
            return button;
        }

        private ScrollViewer BuildLuzConversation()
        {
            thread = new StackPanel { MaxWidth = 706 };
            var divider = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            divider.ColumnDefinitions.Add(new ColumnDefinition());
            divider.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            divider.ColumnDefinitions.Add(new ColumnDefinition());
            divider.Children.Add(new Border { Background = LuzRule, Height = 1 });
            var title = Text("Conversación", 12, Muted);
            title.Margin = new Thickness(12, 0, 12, 0);
            Grid.SetColumn(title, 1);
            divider.Children.Add(title);
            var line = new Border { Background = LuzRule, Height = 1 };
            Grid.SetColumn(line, 2);
            divider.Children.Add(line);
            thread.Children.Add(divider);
            emptyConversation.TextAlignment = TextAlignment.Center;
            emptyConversation.Margin = new Thickness(0, 14, 0, 0);
            thread.Children.Add(emptyConversation);
            thread.Children.Add(threadView);
            var viewer = new ScrollViewer { Content = thread, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, ClipToBounds = true };
            AutomationProperties.SetName(viewer, "Conversación");
            return viewer;
        }

        private Button BuildJumpToEnd()
        {
            var jump = MakeButton("Ir al final de la conversación", Text("↓ Ir al final", 12, Ink), 104, 32, 16,
                BrushOf("#F5213249"), LuzEdge, BrushOf("#EE344D6A"));
            jump.HorizontalAlignment = HorizontalAlignment.Center;
            jump.VerticalAlignment = VerticalAlignment.Bottom;
            jump.Margin = new Thickness(0, 0, 0, 8);
            jump.Visibility = Visibility.Collapsed;
            ToolTipService.SetShowsToolTipOnKeyboardFocus(jump, true);
            jump.Click += delegate { answerBody.ScrollToBottom(); };
            answerBody.ScrollChanged += delegate(object sender, ScrollChangedEventArgs e)
            {
                if (!ReferenceEquals(e.OriginalSource, answerBody)) return; // Ignore nested reply scrollbars.

                const double tolerance = .01;
                double bottom = Math.Max(0, e.ExtentHeight - e.ViewportHeight);
                bool atEnd = e.VerticalOffset >= bottom - tolerance;
                if (!atEnd && e.VerticalChange >= 0 && (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0))
                {
                    double previousBottom = Math.Max(0, e.ExtentHeight - e.ExtentHeightChange -
                        (e.ViewportHeight - e.ViewportHeightChange));
                    // A change in the layout should follow only if the previous view was at the end.
                    if (e.VerticalOffset - e.VerticalChange >= previousBottom - tolerance)
                    {
                        answerBody.ScrollToBottom();
                        return;
                    }
                }
                if (atEnd && jump.IsKeyboardFocused) answerBody.Focus();
                jump.Visibility = atEnd ? Visibility.Collapsed : Visibility.Visible;
            };
            return jump;
        }

        private ScrollViewer BuildLuzMemoryReview(out Button reject)
        {
            var preview = new StackPanel();
            preview.Children.Add(Text("¿Guardar este recuerdo?", 12, Muted));
            preview.Children.Add(suggestedMemory);
            var scroll = new ScrollViewer { Content = preview, MaxHeight = 64,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Collapsed };
            reject = MakeMemoryButton("No guardar");
            reject.Click += delegate { CompleteMemory(false); };
            var accept = MakeMemoryButton("Guardar recuerdo");
            accept.Margin = new Thickness(6, 0, 0, 0);
            accept.Click += delegate { CompleteMemory(true); };
            memoryConfirmation.Children.Add(reject);
            memoryConfirmation.Children.Add(accept);
            thread.Children.Add(scroll);
            thread.Children.Add(memoryConfirmation);
            return scroll;
        }

        private Border BuildLuzComposer(out Button sendButton, out Button dictateButton, out Button crop, out Button selectText,
            out Border attachment, out Button remove)
        {
            var composer = new StackPanel();
            var preview = new DockPanel();
            remove = MakeButton("Quitar contexto adjunto", DrawIcon("M 6,6 L 18,18 M 18,6 L 6,18", 16, Ink),
                34, 34, 8, Brushes.Transparent, Brushes.Transparent, Hover);
            remove.Click += delegate { ClearScreenContext(); Keyboard.Focus(prompt); };
            DockPanel.SetDock(remove, Dock.Right);
            preview.Children.Add(remove);
            var copy = new StackPanel();
            copy.Children.Add(Text("Texto de pantalla", 12, FocusColor));
            contextQuote.LineHeight = 16;
            contextQuote.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            contextQuote.MaxHeight = 32;
            contextQuote.TextTrimming = TextTrimming.CharacterEllipsis;
            copy.Children.Add(contextQuote);
            preview.Children.Add(copy);
            attachment = new Border { Child = preview, Padding = new Thickness(8, 3, 3, 3), Margin = new Thickness(0, 0, 0, 4),
                CornerRadius = new CornerRadius(8), Background = BrushOf("#12B1DBFF"), Visibility = Visibility.Collapsed };
            composer.Children.Add(attachment);
            contextError.Margin = new Thickness(4, 0, 4, 4);
            contextError.Visibility = Visibility.Collapsed;
            composer.Children.Add(contextError);

            var field = new Grid();
            prompt.FontSize = 15;
            prompt.MinHeight = 42;
            prompt.MaxHeight = 125;
            prompt.AcceptsReturn = true;
            prompt.TextWrapping = TextWrapping.Wrap;
            prompt.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            prompt.Foreground = prompt.CaretBrush = Ink;
            prompt.FocusVisualStyle = null;
            prompt.SpellCheck.IsEnabled = false;
            prompt.Template = InputTemplate();
            AutomationProperties.SetName(prompt, "Escribe tu pregunta a Vega");
            AutomationProperties.SetHelpText(prompt, "Enter envía la pregunta. Mayús + Enter añade una línea. Usa «Vega, recuerda que…» para proponer un recuerdo local.");
            prompt.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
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
            prompt.TextChanged += delegate
            {
                watermark.Visibility = prompt.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                ClearDictationStatus();
                UpdateContextControls();
                if (panel.IsVisible) Place();
            };
            composer.Children.Add(field);

            var actions = new DockPanel();
            sendButton = MakeButton(SendLabel, sendIcon, 42, 38, 9, Gradient("#DCFAFF", "#B8EBFF", "#98D9F9"),
                BrushOf("#D5FAFF"), BrushOf("#E9FCFF"));
            sendButton.VerticalAlignment = VerticalAlignment.Bottom;
            sendButton.Click += delegate
            {
                bool streaming = request != null;
                if (!streaming && speech == null) { Submit(); return; }
                if (streaming) Stop();
                else ReleaseVoice();
                SetState("ready", streaming ? "Respuesta detenida" : "Respuesta disponible");
            };
            DockPanel.SetDock(sendButton, Dock.Right);
            actions.Children.Add(sendButton);
            var tools = new WrapPanel();
            crop = ComposerTool("Recortar pantalla", "Pantalla", "M 9,4 H 4 V 9 M 15,4 H 20 V 9 M 4,15 V 20 H 9 M 15,20 H 20 V 15 M 8,8 H 16 V 16 H 8 Z", () => SelectContext(false));
            selectText = ComposerTool("Seleccionar texto", "Texto", "M 5,8 V 5 H 19 V 8 M 12,5 V 19 M 9,19 H 15", () => SelectContext(true));
            dictateButton = ComposerTool("Dictar (demo sin grabación)", "Dictar · demo", "M 9,6 A 3,3 0 0 1 15,6 V 12 A 3,3 0 0 1 9,12 Z M 5,11 V 12 A 7,7 0 0 0 19,12 V 11 M 12,19 V 22 M 9,22 H 15", DictateDemo);
            dictateButton.ToolTip = "Añadir texto de ejemplo, sin grabar";
            tools.Children.Add(crop);
            tools.Children.Add(selectText);
            tools.Children.Add(dictateButton);
            actions.Children.Add(tools);
            // Docking reserves the send button's space; tab order still follows the tool row.
            KeyboardNavigation.SetTabNavigation(actions, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetTabIndex(tools, 0);
            KeyboardNavigation.SetTabIndex(sendButton, 1);
            composer.Children.Add(actions);
            dictationStatus.Margin = new Thickness(4, 5, 4, 0);
            dictationStatus.Visibility = Visibility.Collapsed;
            AutomationProperties.SetLiveSetting(dictationStatus, AutomationLiveSetting.Polite);
            composer.Children.Add(dictationStatus);
            composerFrame = new Border { Child = composer, MaxWidth = 774, Background = fieldBackground, BorderBrush = fieldEdge,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(8, 3, 8, 8) };
            composer.IsKeyboardFocusWithinChanged += delegate
            { composerFrame.BorderBrush = composer.IsKeyboardFocusWithin ? FocusColor : fieldEdge; };
            return composerFrame;
        }

        private Button ComposerTool(string name, string label, string icon, Action click)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(DrawIcon(icon, 15, BrushOf("#A9CCE9")));
            var text = Text(label, 12, Ink);
            text.Margin = new Thickness(5, 0, 0, 0);
            content.Children.Add(text);
            var button = MakeButton(name, content, 0, 38, 8, BrushOf("#09A7C7FF"), BrushOf("#40A0B7DF"), Hover);
            button.Margin = new Thickness(0, 0, 5, 0);
            button.Click += delegate { click(); };
            return button;
        }

        private void DictateDemo()
        {
            if (!dictate.IsEnabled) return;
            string previous = prompt.Text;
            string separator = previous.Length > 0 && !char.IsWhiteSpace(previous[previous.Length - 1]) ? " " : "";
            prompt.Select(previous.Length, 0);
            prompt.SelectedText = separator + "¿Puedes explicarme el orden de las compensaciones?";
            prompt.Select(prompt.Text.Length, 0);
            dictationStatus.Text = "Dictado simulado: texto de ejemplo añadido. No se grabó ni se envió nada.";
            dictationStatus.Visibility = Visibility.Visible;
            Place();
            Keyboard.Focus(prompt);
            Announce(dictationStatus);
        }

        private void SetLuzStatus(string label, string color)
        {
            statusLamp.Background = BrushOf(color);
            if (status.Text == label) return;
            status.Text = label;
            if (status.IsVisible) Announce(status);
        }

        private static void Announce(TextBlock text)
        {
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(text);
            if (peer != null) peer.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
        }

        private void ClearDictationStatus()
        {
            dictationStatus.Text = "";
            dictationStatus.Visibility = Visibility.Collapsed;
        }

        private Border BuildLuzPanel(Border header, Border composer)
        {
            luzLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            luzLayout.RowDefinitions.Add(new RowDefinition());
            luzLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            luzLayout.Children.Add(header);
            var conversationArea = new Grid();
            conversationArea.Children.Add(answerBody);
            var jumpToEnd = BuildJumpToEnd();
            conversationArea.Children.Add(jumpToEnd);
            Grid.SetRow(conversationArea, 1);
            luzLayout.Children.Add(conversationArea);
            Grid.SetRow(composer, 2);
            luzLayout.Children.Add(composer);
            // Only extremely short work areas need a second scroll surface to keep the chrome reachable.
            var viewport = new ScrollViewer { Content = luzLayout, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            return new Border { Child = viewport, CornerRadius = new CornerRadius(22), BorderBrush = LuzEdge,
                BorderThickness = new Thickness(1), Background = Gradient("#EA1D273B", "#F5101827", "#F0151A2B"),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Direction = 270, Color = ColorOf("#050817"), Opacity = .52 } };
        }

        private void SizeLuzPanel(Size size)
        {
            panel.Width = size.Width;
            panel.Height = size.Height;
            bool narrow = size.Width < 580, compact = size.Width < 320;
            panel.CornerRadius = new CornerRadius(maximized ? 13 : narrow ? 14 : 22);
            titlebar.Margin = narrow ? new Thickness(7, 3, 7, 5) : new Thickness(13, 8, 13, 8);
            wordmark.Width = compact ? 65 : narrow ? 76 : 88;
            titlebar.ColumnDefinitions[2].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(titleControls, narrow ? 1 : 2);
            Grid.SetColumn(statusPill, narrow ? 0 : 1);
            Grid.SetColumnSpan(statusPill, narrow ? 2 : 1);
            Grid.SetRow(statusPill, narrow ? 1 : 0);
            statusPill.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            statusPill.Margin = narrow ? new Thickness(4, 2, 0, 0) : new Thickness(0);
            foreach (UIElement control in titleControls.Children)
            {
                var button = control as ButtonBase;
                if (button == null) continue;
                button.Width = compact ? 34 : narrow ? 40 : 42;
                button.Height = narrow ? 34 : 42;
            }
            thread.Margin = narrow ? new Thickness(13, 16, 13, 14) : new Thickness(33, 24, 33, 22);
            composerFrame.Margin = compact ? new Thickness(7, 0, 7, 7) : narrow ? new Thickness(12, 0, 12, 11) : new Thickness(32, 0, 32, 18);
            var measure = new Size(Math.Max(0, size.Width - 2), double.PositiveInfinity);
            var header = luzLayout.Children[0];
            header.Measure(measure);
            composerFrame.Measure(measure);
            luzLayout.Height = Math.Max(size.Height - 2, header.DesiredSize.Height + composerFrame.DesiredSize.Height + 64);
        }

        private static void SetButtonLabel(ButtonBase button, string name)
        {
            button.ToolTip = name;
            AutomationProperties.SetName(button, name);
        }

        private static Viewbox VegaMark(bool full)
        {
            // Approved vector marks, translated to WPF path geometry.
            var mark = new Canvas { Width = full ? 452 : 146, Height = full ? 124 : 146, IsHitTestVisible = false };
            double top = full ? -20 : 0;
            var glow = new Ellipse { Width = 50, Height = 50, Fill = new RadialGradientBrush(ColorOf("#7525F4FF"), ColorOf("#0025F4FF")) };
            Canvas.SetLeft(glow, full ? 34 : 48);
            Canvas.SetTop(glow, 24 + top);
            mark.Children.Add(glow);
            const string v = "M 17,42 H 40 L 73,121 L 106,42 H 129 L 89,130 Q 84,141 73,141 Q 62,141 57,130 Z";
            const string ega = "M 221,42 V 61 H 164 Q 157,61 157,69 V 81 H 219 V 99 H 157 V 113 Q 157,121 165,121 H 222 V 140 H 163 Q 137,140 137,114 V 68 Q 137,42 163,42 Z M 328,42 V 61 H 280 Q 255,61 255,85 V 97 Q 255,121 280,121 H 310 V 99 H 281 V 81 H 330 V 135 Q 326,140 314,140 H 279 Q 234,140 234,97 V 85 Q 234,42 279,42 Z M 339,140 L 379,53 Q 384,41 396,41 Q 408,41 413,53 L 453,140 H 430 L 421,120 H 379 L 387,102 H 413 L 396,62 L 362,140 Z";
            var lettering = new Path { Data = Geometry.Parse(full ? v + " " + ega : v), Fill = BrushOf("#F5FDFF"),
                RenderTransform = new TranslateTransform(full ? -14 : 0, top) };
            mark.Children.Add(lettering);
            var dot = new Ellipse { Width = 22, Height = 22, Fill = BrushOf("#25F4FF") };
            Canvas.SetLeft(dot, full ? 48 : 62);
            Canvas.SetTop(dot, 38 + top);
            mark.Children.Add(dot);
            return new Viewbox { Child = mark, Width = full ? 88 : 20, IsHitTestVisible = false };
        }

        private sealed class LuzEntry
        {
            internal readonly StackPanel View = new StackPanel { Margin = new Thickness(0, 0, 0, 20), Focusable = true };

            private MarkdownReply reply;
            private readonly StackPanel answer = new StackPanel();
            private readonly Action<string> copyText;
            private readonly ReplyCopy copyReply;
            internal readonly VersionControls VersionActions;
            internal readonly StackPanel QuestionPanel;
            internal readonly TextBlock QuestionText;
            internal readonly Button EditMessage;
            internal ReplyVersions Versions;
            private StringBuilder replyBuffer = new StringBuilder();
            internal string RawReply { get; private set; }
            internal readonly TextBlock Notice = Text("", 14, Muted);
            internal readonly TextBlock ScreenSource = Text("Texto de pantalla", 12, Muted);
            internal readonly TextBlock Waiting = Text("Pensando…", 14, Muted);
            internal readonly Button Read, Retry;
            internal bool Retain;

            internal LuzEntry(string question, DateTime? time, Action<string> copyText,
                Action<LuzEntry> again, Action<LuzEntry, int> select, Action<LuzEntry> edit, Action<LuzEntry> retry)
            {
                this.copyText = copyText;
                reply = BuildReply();
                View.Tag = this;
                KeyboardNavigation.SetIsTabStop(View, false);
                AutomationProperties.SetLiveSetting(Notice, AutomationLiveSetting.Polite);
                Notice.Visibility = ScreenSource.Visibility = Waiting.Visibility = Visibility.Collapsed;
                if (question.Length != 0)
                {
                    QuestionPanel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 535,
                        Margin = new Thickness(28, 0, 0, 19) };
                    QuestionPanel.Children.Add(Meta("Tú", time, HorizontalAlignment.Right));
                    var bubble = new DockPanel { HorizontalAlignment = HorizontalAlignment.Right };
                    EditMessage = MakeButton("Editar mensaje", DrawIcon("M 5,15 L 15,5 L 19,9 L 9,19 H 5 Z M 13,7 L 17,11", 17, Ink),
                        36, 34, 8, Brushes.Transparent, Brushes.Transparent, Hover);
                    EditMessage.Visibility = Visibility.Collapsed;
                    ToolTipService.SetShowsToolTipOnKeyboardFocus(EditMessage, true);
                    EditMessage.Click += delegate { edit(this); };
                    DockPanel.SetDock(EditMessage, Dock.Right);
                    bubble.Children.Add(EditMessage);
                    QuestionText = Text(question, 15, Ink);
                    bubble.Children.Add(new Border { Child = QuestionText, Padding = new Thickness(13, 9, 13, 9),
                        Background = Gradient("#353C5E", "#303859", "#2C3453"), BorderBrush = BrushOf("#3F9CADF0"),
                        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(15, 15, 5, 15) });
                    QuestionPanel.Children.Add(bubble);
                    View.Children.Add(QuestionPanel);
                }
                var assistant = new DockPanel { MaxWidth = 660, HorizontalAlignment = HorizontalAlignment.Left };
                if (question.Length != 0)
                {
                    var avatar = new Border { Child = VegaMark(false), Width = 32, Height = 32,
                        CornerRadius = new CornerRadius(9), Background = BrushOf("#1389C9E5"), BorderBrush = BrushOf("#40A0C9E3"),
                        BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 9, 0) };
                    assistant.Children.Add(avatar);
                }
                if (question.Length != 0) answer.Children.Add(Meta("Vega", time, HorizontalAlignment.Left));
                answer.Children.Add(Waiting);
                answer.Children.Add(reply);
                answer.Children.Add(Notice);
                Read = MakeButton("Reproducir de nuevo", null, 36, 34, 8, Brushes.Transparent, Brushes.Transparent, Hover);
                Read.Tag = this;
                SetReading(false);
                Read.Visibility = Visibility.Collapsed;
                var tools = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                ScreenSource.Margin = new Thickness(0, 0, 9, 0);
                tools.Children.Add(ScreenSource);
                tools.Children.Add(Read);
                copyReply = new ReplyCopy("Copiar respuesta completa", "Respuesta copiada", () => RawReply, copyText);
                copyReply.Button.Visibility = Visibility.Collapsed;
                tools.Children.Add(copyReply.Button);
                Retry = MakeMemoryButton("Reintentar");
                Retry.Visibility = Visibility.Collapsed;
                Retry.Click += delegate { retry(this); };
                tools.Children.Add(Retry);
                VersionActions = new VersionControls(tools, () => again(this), step => select(this, step));
                answer.Children.Add(tools);
                answer.Children.Add(copyReply.Feedback);
                assistant.Children.Add(answer);
                View.Children.Add(assistant);
            }

            private MarkdownReply BuildReply()
            {
                return new MarkdownReply(Ink, body => ReplyCopy.Code(body, copyText));
            }

            internal void ReplaceReply(string selected)
            {
                ResetReply();
                AppendReply(selected);
                FinishReply();
            }

            internal void RestartReply()
            {
                Notice.Visibility = Visibility.Collapsed;
                ResetReply();
            }

            internal void ShowRetryGuidance(string message)
            {
                var guidance = Text(message, 14, Muted);
                AutomationProperties.SetLiveSetting(guidance, AutomationLiveSetting.Polite);
                answer.Children.Insert(answer.Children.IndexOf(Notice) + 1, guidance);
                Announce(guidance);
            }

            private void ResetReply()
            {
                int index = answer.Children.IndexOf(reply);
                answer.Children.RemoveAt(index);
                copyReply.Button.Visibility = Visibility.Collapsed; // Clear feedback for the previous version.
                reply = BuildReply();
                answer.Children.Insert(index, reply);
                replyBuffer = new StringBuilder();
                RawReply = null;
            }

            internal void AppendReply(string delta)
            {
                replyBuffer.Append(delta);
                reply.Append(delta);
            }

            internal void FinishReply()
            {
                RawReply = replyBuffer.ToString();
                replyBuffer = null;
                reply.Finish();
                if (RawReply.Length != 0) copyReply.Button.Visibility = Visibility.Visible;
            }

            internal void SetReading(bool reading)
            {
                SetButtonLabel(Read, reading ? "Detener lectura" : "Reproducir de nuevo");
                Read.Content = DrawIcon(reading ? "M 6,6 H 18 V 18 H 6 Z" : "M 4,9 H 8 L 12,5 V 19 L 8,15 H 4 Z M 15,8 Q 20,12 15,16 M 17,5 Q 24,12 17,19", 17, reading ? FocusColor : Muted);
            }

            private static StackPanel Meta(string name, DateTime? time, HorizontalAlignment alignment)
            {
                var meta = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = alignment,
                    Margin = new Thickness(0, 2, 0, 5), Height = 22 };
                var author = Text(name, 13, Ink);
                author.FontWeight = FontWeights.SemiBold;
                meta.Children.Add(author);
                if (time.HasValue)
                {
                    var timestamp = Text(time.Value.ToString("HH:mm"), 11, Muted);
                    timestamp.Margin = new Thickness(8, 0, 0, 0);
                    meta.Children.Add(timestamp);
                }
                return meta;
            }
        }
    }
}
