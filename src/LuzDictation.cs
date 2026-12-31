using System;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Vega
{
    internal sealed partial class Overlay
    {
        private const string DictateLabel = "Dictar (F8)", StopDictationLabel = "Detener dictado (F8)";
        private const string MicShape = "M 9,6 A 3,3 0 0 1 15,6 V 12 A 3,3 0 0 1 9,12 Z M 5,11 V 12 A 7,7 0 0 0 19,12 V 11 M 12,19 V 22 M 9,22 H 15";
        private readonly TextBlock dictationStatus = Text("", 12, Muted);
        private readonly TextBlock dictationWave = Text("", 12, FocusColor);
        private readonly DispatcherTimer dictationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly Func<CancellationToken, DictationSession> createDictation;
        private DictationSession dictationSession;
        private CancellationTokenSource dictationCancellation;
        private DictationState displayedDictationState;
        private bool dictationStopping;
        private bool DictationActive { get { return dictationCancellation != null; } }

        private Button BuildDictationButton()
        {
            var button = MakeButton(DictateLabel, DrawIcon(MicShape, 18, FocusColor), 42, 38, 9,
                BrushOf("#09A7C7FF"), BrushOf("#40A0B7DF"), Hover);
            button.VerticalAlignment = VerticalAlignment.Bottom;
            button.Margin = new Thickness(0, 0, 5, 0);
            ToolTipService.SetShowsToolTipOnKeyboardFocus(button, true);
            AutomationProperties.SetHelpText(button, "Inicia o detiene el dictado local. Esc cancela. El texto se añade al borrador sin enviarlo.");
            button.Click += delegate { ToggleDictation(); };
            return button;
        }

        private DockPanel BuildDictationStatus()
        {
            dictationWave.Margin = new Thickness(0, 0, 6, 0);
            dictationWave.Visibility = dictationStatus.Visibility = Visibility.Collapsed;
            AutomationProperties.SetLiveSetting(dictationStatus, AutomationLiveSetting.Polite);
            var row = new DockPanel { Margin = new Thickness(4, 0, 4, 0) };
            row.Children.Add(dictationWave);
            row.Children.Add(dictationStatus);
            return row;
        }

        private async void ToggleDictation()
        {
            if (!dictate.IsVisible || !dictate.IsEnabled) return;
            NoteInteraction();
            if (DictationActive)
            {
                if (dictationSession.Status.State >= DictationState.Transcribing) return;
                dictationStopping = true;
                dictationSession.Stop();
                if (dictate.IsKeyboardFocused) Keyboard.Focus(prompt);
                UpdateDictationButton();
                return;
            }

            using (var pending = new CancellationTokenSource())
            {
                dictationSession = createDictation(pending.Token);
                dictationCancellation = pending;
                dictationStopping = false;
                displayedDictationState = DictationState.Starting;
                Keyboard.Focus(prompt);
                UpdateContextControls();
                UpdateReplyControls();
                ShowDictationStatus("Abriendo el micrófono…");
                dictationTimer.Start();
                string text = null, problem = null;
                try { text = await dictationSession.Completion; }
                catch (OperationCanceledException) { problem = "Dictado cancelado."; }
                catch (InvalidOperationException error) { problem = error.Message; }
                catch (TimeoutException error) { problem = error.Message; }

                // A cancelled take still owns its resources until Completion settles,
                // but no longer owns the composer, timer or status.
                if (!ReferenceEquals(dictationCancellation, pending) || pending.IsCancellationRequested) return;
                EndDictation();
                if (problem != null) ShowDictationStatus(problem);
                else if (string.IsNullOrWhiteSpace(text)) ShowDictationStatus("No se detectó voz.");
                else
                {
                    AppendDictation(text.Trim());
                    ShowDictationStatus("Dictado añadido al borrador.");
                }
            }
        }

        private void AppendDictation(string text)
        {
            string previous = prompt.Text;
            int start = prompt.SelectionStart, length = prompt.SelectionLength;
            string separator = previous.Length > 0 && !char.IsWhiteSpace(previous[previous.Length - 1]) ? " " : "";
            prompt.Select(previous.Length, 0);
            prompt.SelectedText = separator + text;
            prompt.Select(start == previous.Length ? prompt.Text.Length : start, length);
        }

        private void UpdateDictationButton()
        {
            bool stopping = DictationActive && (dictationStopping || displayedDictationState >= DictationState.Transcribing);
            string label = DictationActive && !stopping ? StopDictationLabel : DictateLabel;
            if (AutomationProperties.GetName(dictate) != label)
            {
                SetButtonLabel(dictate, label);
                dictate.Content = DrawIcon(label == StopDictationLabel ? "M 6,6 H 18 V 18 H 6 Z" : MicShape, 18, FocusColor);
            }
            dictate.IsEnabled = CanChangeComposerContext && !stopping;
        }

        private void PollDictation()
        {
            var sample = dictationSession.Status;
            bool changed = displayedDictationState != sample.State;
            displayedDictationState = sample.State;
            if (sample.State == DictationState.Recording)
            {
                const string bars = "▁▂▃▄▅▆▇█";
                int height = Math.Min(7, (int)Math.Round(sample.Peak * 8));
                dictationWave.Text = new string(new[] { bars[height / 3], bars[height / 2], bars[height], bars[height / 2], bars[height / 3] });
                dictationWave.Visibility = Visibility.Visible;
                string label = "Grabando · " + sample.Elapsed.ToString(@"m\:ss");
                if (changed) ShowDictationStatus(label, waves: true);
                else if (dictationStatus.Text != label) dictationStatus.Text = label;
            }
            else if (changed)
            {
                UpdateDictationButton();
                if (sample.State == DictationState.Transcribing) ShowDictationStatus("Transcribiendo…");
            }
        }

        private void CancelDictation()
        {
            var pending = dictationCancellation;
            if (pending == null) return;
            EndDictation();
            ClearDictationStatus();
            pending.Cancel();
        }

        private void EndDictation()
        {
            dictationTimer.Stop();
            dictationSession = null;
            dictationCancellation = null;
            idleOrHoverSince = null;
            UpdateContextControls();
            UpdateReplyControls();
        }

        private void ShowDictationStatus(string message, bool waves = false)
        {
            dictationWave.Visibility = waves ? Visibility.Visible : Visibility.Collapsed;
            dictationStatus.Text = message;
            dictationStatus.Visibility = Visibility.Visible;
            Place();
            Announce(dictationStatus);
        }

        private void ClearDictationStatus()
        {
            dictationWave.Visibility = dictationStatus.Visibility = Visibility.Collapsed;
            dictationWave.Text = dictationStatus.Text = "";
        }
    }
}
