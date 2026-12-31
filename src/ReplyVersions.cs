using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Vega
{
    internal sealed partial class Overlay
    {
        private const string StaleReplyHistory = "No se cambió la versión: el historial ya no coincide con esta respuesta.";
        private LuzEntry latestReply;
        private bool regeneratingReply;

        private sealed class ReplyVersions
        {
            private readonly List<string> answers = new List<string>();
            internal readonly string Question;
            internal readonly Guid? ThreadId;
            internal long? WritableTurnId;
            internal string PersistedQuestion;
            internal string PersistedAnswer;
            internal Conversation Before;
            internal bool HistoryStale;
            internal int Index;
            internal int? ComparedIndex;
            internal int ViewedIndex { get { return ComparedIndex ?? Index; } }
            internal int Count { get { return answers.Count; } }
            internal string this[int index] { get { return answers[index]; } }

            internal ReplyVersions(string question, string answer, Conversation before, Guid? threadId, long? turnId)
            {
                Question = question;
                Before = before;
                ThreadId = threadId;
                WritableTurnId = turnId;
                PersistedQuestion = threadId.HasValue ? question : null;
                PersistedAnswer = threadId.HasValue ? answer : null;
                answers.Add(answer);
            }

            internal void Add(string answer) { answers.Add(answer); }
        }

        private void TrackLatestReply(string question, Conversation before, Guid? threadId, long? turnId)
        {
            latestReply = activeEntry;
            latestReply.Versions = new ReplyVersions(question, activeEntry.RawReply, before, threadId, turnId);
            UpdateReplyControls();
        }

        private void FreezeLatestReply()
        {
            if (latestReply == null) return;
            latestReply.Versions.Before = null;
            latestReply.VersionActions.Update(latestReply.Versions, false);
            if (latestReply.EditMessage != null) latestReply.EditMessage.Visibility = Visibility.Collapsed;
            latestReply = null;
        }

        private bool ReplyActionsAvailable
        {
            get { return messageEditor == null && !pickingScreen && request == null && !DictationActive; }
        }

        private void UpdateReplyControls()
        {
            foreach (FrameworkElement row in threadView.Children)
            {
                var entry = (LuzEntry)row.Tag;
                entry.Read.IsEnabled = request == null && !DictationActive;
                if (entry.Versions == null) continue;
                entry.VersionActions.Update(entry.Versions, ReplyActionsAvailable);
                if (entry.EditMessage != null)
                {
                    entry.EditMessage.Visibility = entry == latestReply ? Visibility.Visible : Visibility.Collapsed;
                    entry.EditMessage.IsEnabled = ReplyActionsAvailable;
                }
            }
        }

        private bool CanUseReplyControls(LuzEntry entry)
        {
            return entry.View.IsVisible && ReplyActionsAvailable;
        }

        private void RegenerateReply(LuzEntry entry)
        {
            if (entry != latestReply || !CanUseReplyControls(entry)) return;
            var settings = ReadSettings();
            if (!CheckReplySettings(entry, settings)) return;
            Search(entry.Versions.Question, settings, entry);
        }

        private void SelectReply(LuzEntry entry, int step)
        {
            if (!CanUseReplyControls(entry)) return;
            var versions = entry.Versions;
            int index = versions.ViewedIndex + step;
            if (index < 0 || index >= versions.Count) return;
            if (versions.Before == null)
            {
                // Comparing a frozen turn changes presentation only, never the chosen index.
                versions.ComparedIndex = index;
                ShowReplyVersion(entry, versions[index]);
            }
            else
            {
                entry.Notice.Visibility = Visibility.Collapsed;
                if (!ApplyReplyVersion(entry, ReadSettings(), index, versions[index])) return;
            }
            if (speech != null) FinishSpeech();
        }

        private bool CheckReplySettings(LuzEntry entry, ChatSettings settings, bool editing = false)
        {
            if (settings == null || EngineChanged(lastChatSettings, settings))
            {
                ShowNotice(editing ? "No se aplicó la edición: la configuración cambió o no se pudo leer."
                    : "No se cambió la versión: la configuración cambió o no se pudo leer.", entry);
                return false;
            }
            if (!settings.SaveHistory && WasSaving(lastChatSettings)) DetachHistory();
            var versions = entry.Versions;
            if (!versions.WritableTurnId.HasValue || !versions.HistoryStale) return true;
            ShowNotice(editing ? StaleEditHistory : StaleReplyHistory, entry);
            return false;
        }

        private bool ApplyReplyVersion(LuzEntry entry, ChatSettings settings, int index, string answer)
        {
            if (!CheckReplySettings(entry, settings)) return false;
            var versions = entry.Versions;
            if (settings.SaveHistory && versions.WritableTurnId.HasValue)
            {
                try
                {
                    bool changed = answer != versions.PersistedAnswer;
                    // The write API returns false for equal answers even if the last turn still matches.
                    bool matched = changed
                        ? History.TryReplaceLastAnswer(versions.ThreadId.Value, versions.WritableTurnId.Value,
                            versions.PersistedQuestion, versions.PersistedAnswer, answer)
                        : MatchesSavedReply(versions);
                    if (!matched)
                    {
                        versions.HistoryStale = true;
                        ShowNotice(StaleReplyHistory, entry);
                        return false;
                    }
                    if (changed)
                    {
                        versions.PersistedAnswer = answer;
                        searchRevision++;
                    }
                }
                catch (Exception error)
                {
                    if (!IsHistoryError(error)) throw;
                    ShowNotice("No se pudo guardar la versión en el historial. Se conservó la versión anterior.", entry);
                    return false;
                }
            }

            if (index == versions.Count) versions.Add(answer);
            versions.Index = index;
            RebuildReplyContext(versions, answer);
            ShowReplyVersion(entry, answer);
            if (versions.ThreadId.HasValue && (versions.Question != versions.PersistedQuestion || answer != versions.PersistedAnswer))
                ShowNotice("La versión cambió solo en esta sesión. El historial conserva la respuesta guardada.", entry);
            return true;
        }

        private void RebuildReplyContext(ReplyVersions versions, string answer)
        {
            conversation = versions.Before.Copy();
            conversation.Add(versions.Question, answer, versions.ThreadId);
        }

        private bool MatchesSavedReply(ReplyVersions versions)
        {
            var thread = History.ReadThread(versions.ThreadId.Value);
            if (thread == null || thread.Turns.Length == 0 || thread.LastTurnId != versions.WritableTurnId) return false;
            var last = thread.Turns[thread.Turns.Length - 1];
            return last.Item1 == versions.PersistedQuestion && last.Item2 == versions.PersistedAnswer;
        }

        private void ShowReplyVersion(LuzEntry entry, string answer)
        {
            double offset = answerBody.VerticalOffset;
            entry.ReplaceReply(answer);
            answerBody.ScrollToVerticalOffset(offset);
            entry.VersionActions.Update(entry.Versions, ReplyActionsAvailable);
        }

        private sealed class VersionControls
        {
            private readonly Button regenerate, previous, next;
            private readonly TextBlock position = Text("", 12, Muted);
            private readonly StackPanel selector = new StackPanel { Orientation = Orientation.Horizontal };

            internal VersionControls(WrapPanel tools, Action again, Action<int> select)
            {
                regenerate = ActionButton("Regenerar respuesta", "↻", again);
                previous = ActionButton("Versión anterior", "‹", () => select(-1));
                next = ActionButton("Versión siguiente", "›", () => select(1));
                AutomationProperties.SetLiveSetting(position, AutomationLiveSetting.Polite);
                selector.Children.Add(previous);
                selector.Children.Add(position);
                selector.Children.Add(next);
                tools.Children.Add(regenerate);
                tools.Children.Add(selector);
                regenerate.Visibility = selector.Visibility = Visibility.Collapsed;
            }

            private static Button ActionButton(string name, string glyph, Action click)
            {
                var button = MakeButton(name, Text(glyph, 18, Ink), 36, 34, 8,
                    Brushes.Transparent, Brushes.Transparent, Hover);
                ToolTipService.SetShowsToolTipOnKeyboardFocus(button, true);
                button.Click += delegate { if (button.IsVisible && button.IsEnabled) click(); };
                return button;
            }

            internal void Update(ReplyVersions versions, bool enabled)
            {
                bool latest = versions.Before != null;
                regenerate.Visibility = latest ? Visibility.Visible : Visibility.Collapsed;
                regenerate.IsEnabled = enabled;
                selector.Visibility = versions.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                int viewed = versions.ViewedIndex;
                previous.IsEnabled = enabled && viewed > 0;
                next.IsEnabled = enabled && viewed + 1 < versions.Count;
                string fraction = (viewed + 1) + "/" + versions.Count;
                string label = latest ? fraction : "Ver " + fraction + " · elegida " + (versions.Index + 1);
                if (position.Text == label) return;
                SetButtonLabel(previous, latest ? "Versión anterior" : "Comparar versión anterior");
                SetButtonLabel(next, latest ? "Versión siguiente" : "Comparar versión siguiente");
                position.Text = label;
                string spoken = (viewed + 1) + " de " + versions.Count;
                AutomationProperties.SetName(position, latest ? "Versión " + spoken :
                    "Comparación: versión " + spoken + ". Versión elegida: " + (versions.Index + 1));
                if (position.IsVisible) Announce(position);
            }
        }
    }
}
