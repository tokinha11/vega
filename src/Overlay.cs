using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Vega
{
    internal sealed class Overlay : Window
    {
        private const string Question = "¿Qué es el patrón Saga?";
        private const string Response = "Una Saga coordina una operación entre microservicios mediante transacciones locales. Si un paso falla, los servicios ejecutan acciones compensatorias para deshacer el efecto de los pasos anteriores. En la clase se explica en el minuto 42:05.";
        private const string Placeholder = "Escribe tu pregunta a Vega…";
        private const double Gutter = 28;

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
        private readonly Button mic;
        private readonly Button replay;
        private readonly Button close;
        private readonly Border answer;
        private readonly ScrollViewer answerBody;
        private readonly TextBlock query = Text("", 15, Ink);
        private readonly TextBlock transcript = Text("", 14, BrushOf("#DCE8F9"));
        private readonly TextBlock source = Text("", 12, BrushOf("#BAC9E5"));
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private Action next;
        private SpeechSynthesizer speech;
        private bool arriving;

        public Overlay()
        {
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
            timer.Tick += OnTimer;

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
            var caption = Text("RESPUESTA DE VEGA", 10, BrushOf("#C0D0EA"));
            caption.FontFamily = new FontFamily("Consolas");
            query.FontWeight = FontWeights.SemiBold;
            query.Margin = new Thickness(0, 3, 0, 6);
            transcript.LineHeight = 22;
            body.Children.Add(query);
            body.Children.Add(transcript);
            answerBody = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var card = new StackPanel();
            card.Children.Add(caption);
            card.Children.Add(answerBody);
            var answerFoot = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            answerFoot.ColumnDefinitions.Add(new ColumnDefinition());
            answerFoot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            source.Inlines.Add(new Run("Clase «Microservicios» · "));
            source.Inlines.Add(new Run("42:05") { Foreground = BrushOf("#B7F4FF"), FontFamily = new FontFamily("Consolas") });
            answerFoot.Children.Add(source);
            var replayContent = new StackPanel { Orientation = Orientation.Horizontal };
            var replayInk = BrushOf("#D1E8FF");
            replayContent.Children.Add(DrawIcon("M 2,7 A 6,6 0 1 1 3,11 M 2,3 L 2,7 L 6,7", 15, replayInk));
            var replayText = Text("Reproducir de nuevo", 12, replayInk);
            replayText.Margin = new Thickness(8, 0, 0, 0);
            replayContent.Children.Add(replayText);
            replay = MakeButton("Reproducir de nuevo", replayContent, 0, 44, 9, Brushes.Transparent, Brushes.Transparent, Hover);
            replay.Click += delegate { Speak(); };
            Grid.SetColumn(replay, 1);
            answerFoot.Children.Add(replay);
            card.Children.Add(answerFoot);
            answer = Glass(card, 16, new Thickness(17, 15, 17, 15));
            answer.Margin = new Thickness(0, 0, 0, 12);
            answer.Visibility = Visibility.Collapsed;
            lower.Children.Add(answer);

            var bar = new Grid();
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mic = MakeButton("Simular pregunta por voz", DrawIcon("M 9,6 A 3,3 0 0 1 15,6 L 15,12 A 3,3 0 0 1 9,12 Z M 6,11 L 6,12 A 6,6 0 0 0 18,12 L 18,11 M 12,18 L 12,21 M 9,21 L 15,21", 22, BrushOf("#081522")),
                44, 44, 11, Gradient("#D2FBFF", "#90DCFB", "#B8B2FF"), BrushOf("#DBFFFF"), Gradient("#EEFEFF", "#B9EFFF", "#CBC4FF"));
            mic.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Color = ColorOf("#76DAFA"), Opacity = .31 };
            mic.Click += delegate { Search(Question, true); };
            bar.Children.Add(mic);

            var field = new Grid { Margin = new Thickness(6, 0, 6, 0) };
            prompt.FontSize = 15;
            prompt.Foreground = Ink;
            prompt.CaretBrush = Ink;
            prompt.VerticalContentAlignment = VerticalAlignment.Center;
            prompt.FocusVisualStyle = null;
            prompt.SpellCheck.IsEnabled = false;
            prompt.Template = InputTemplate();
            AutomationProperties.SetName(prompt, "Escribe tu pregunta a Vega");
            AutomationProperties.SetHelpText(prompt, "Prueba con «¿Qué es el patrón Saga?»");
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
            Grid.SetColumn(field, 1);
            bar.Children.Add(field);

            var send = MakeButton("Enviar pregunta", DrawIcon("M 12,19 L 12,5 M 6,11 L 12,5 L 18,11", 20, BrushOf("#D9E8FF")),
                44, 44, 11, Brushes.Transparent, PanelEdge, Hover);
            send.Click += delegate { Submit(); };
            Grid.SetColumn(send, 2);
            bar.Children.Add(send);
            lower.Children.Add(Glass(bar, 19, new Thickness(7)));
            var hint = Text("Prueba con «¿Qué es el patrón Saga?»", 12, Muted);
            hint.Margin = new Thickness(0, 13, 0, 0);
            hint.TextAlignment = TextAlignment.Center;
            lower.Children.Add(hint);

            close = MakeButton("Cerrar (Esc)", DrawIcon("M 7,7 L 17,17 M 17,7 L 7,17", 18, Muted),
                44, 44, 9, Brushes.Transparent, Brushes.Transparent, Hover);
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Click += delegate { Dismiss(); };
            content.Children.Add(close);
            SetState("idle", "Lista para escucharte");
        }

        public void InvokeFrom(Point tray)
        {
            if (!IsVisible)
            {
                SetState("idle", "Lista para escucharte");
                Place(SystemParameters.ClientAreaAnimation ? (Point?)tray : null);
                Show();
            }
            Activate();
            Keyboard.Focus(mic.IsEnabled ? (IInputElement)mic : prompt);
        }

        public void Dismiss()
        {
            Stop();
            if (IsVisible) Hide();
            ClearArrival();
            answer.Visibility = Visibility.Collapsed;
            SetState("idle", "Lista para escucharte");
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
            answerBody.MaxHeight = Math.Max(60, work.Height - orb.Width * 382 / 440 - 300);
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
            var text = prompt.Text.Trim();
            if (text.Length == 0) Keyboard.Focus(prompt);
            else Search(text, false);
        }

        private void Search(string text, bool byVoice)
        {
            Stop();
            answer.Visibility = Visibility.Collapsed;
            Place(null);
            if (byVoice)
            {
                SetState("listening", "Escuchando…");
                After(1250, delegate { Think(text); });
            }
            else Think(text);
        }

        private void Think(string text)
        {
            SetState("thinking", "Consultando la clase…");
            After(900, delegate
            {
                bool matched = Regex.IsMatch(text, @"\bsaga\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                query.Text = text;
                transcript.Text = matched ? Response : "Esta demostración solo incluye la consulta sobre el patrón Saga. Prueba con «¿Qué es el patrón Saga?».";
                source.Visibility = replay.Visibility = matched ? Visibility.Visible : Visibility.Collapsed;
                answerBody.ScrollToTop();
                answer.Visibility = Visibility.Visible;
                Place(null);
                if (matched) Speak();
                else SetState("ready", "Consulta fuera de la demostración");
            });
        }

        private void SetState(string name, string label)
        {
            orb.SetState(name);
            status.Text = label.ToUpperInvariant();
            mic.IsEnabled = name != "listening" && name != "thinking";
            replay.IsEnabled = name != "speaking";
            bool pulse = SystemParameters.ClientAreaAnimation && (name == "listening" || name == "speaking");
            for (int i = 0; i < signal.Length; i++)
            {
                signal[i].BeginAnimation(ScaleTransform.ScaleYProperty, pulse
                    ? new DoubleAnimation(1, .35, TimeSpan.FromMilliseconds(500)) { AutoReverse = true,
                        RepeatBehavior = new RepeatBehavior(4), BeginTime = TimeSpan.FromMilliseconds(125 * i) }
                    : null);
            }
        }

        private void After(int milliseconds, Action callback)
        {
            timer.Stop();
            next = callback;
            timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
            timer.Start();
        }

        private void OnTimer(object sender, EventArgs e)
        {
            timer.Stop();
            var callback = next;
            next = null;
            if (IsVisible && callback != null) callback();
        }

        private void Stop()
        {
            timer.Stop();
            next = null;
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
            Stop();
            SetState("speaking", "Vega está respondiendo");
            After(TryVoice() ? 24000 : 4000, FinishSpeech);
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
                    speech.SpeakAsync(Response.Replace("42:05", "cuarenta y dos con cinco segundos"));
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
                if (!ReferenceEquals(sender, speech)) return;
                if (e.Error != null || e.Cancelled)
                {
                    ReleaseVoice();
                    After(4000, FinishSpeech);
                }
                else FinishSpeech();
            }));
        }

        private void FinishSpeech()
        {
            Stop();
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
