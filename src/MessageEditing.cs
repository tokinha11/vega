using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Vega
{
    internal sealed partial class Overlay
    {
        private const string StaleEditHistory = "No se guardó la edición: el historial ya no coincide con este intercambio.";
        private MessageEditor messageEditor;
        private IInputElement ChatInput { get { return messageEditor == null ? prompt : messageEditor.Input; } }

        private void BeginMessageEdit(LuzEntry entry)
        {
            if (entry != latestReply || !CanUseReplyControls(entry) || !entry.EditMessage.IsEnabled) return;
            if (!CheckReplySettings(entry, ReadSettings(), editing: true)) return;
            if (speech != null) FinishSpeech();
            entry.Notice.Visibility = Visibility.Collapsed;
            var editor = new MessageEditor(entry, () => ConfirmMessageEdit(entry), () => EndMessageEdit(true));
            messageEditor = editor;
            entry.QuestionPanel.Children.Add(editor.View);
            UpdateReplyControls();
            UpdateContextControls();
            editor.Input.Focus();
            editor.Input.SelectAll();
            editor.View.BringIntoView();
        }

        private void EndMessageEdit(bool focus)
        {
            var editor = messageEditor;
            if (editor == null) return;
            messageEditor = null;
            editor.Input.IsUndoEnabled = false;
            editor.Input.Clear();
            editor.Entry.QuestionPanel.Children.Remove(editor.View);
            UpdateReplyControls();
            UpdateContextControls();
            if (focus) Keyboard.Focus(editor.Entry.EditMessage);
        }

        private void ConfirmMessageEdit(LuzEntry entry)
        {
            var editor = messageEditor;
            if (editor == null || editor.Entry != entry || entry != latestReply || !editor.Input.IsVisible ||
                pickingScreen || request != null || !editor.HasChange) return;
            var settings = ReadSettings();
            if (!CheckReplySettings(entry, settings, editing: true)) return;
            string question = editor.Question;
            EndMessageEdit(true);
            Search(question, settings, entry, editing: true);
            if (request != null) Keyboard.Focus(entry.View);
        }

        private bool ApplyMessageEdit(LuzEntry entry, ChatSettings settings, string question, string answer)
        {
            if (entry != latestReply || !CheckReplySettings(entry, settings, editing: true)) return false;
            var previous = entry.Versions;
            bool written = settings.SaveHistory && previous.WritableTurnId.HasValue;
            if (written)
            {
                try
                {
                    if (!History.TryReplaceLastTurn(previous.ThreadId.Value, previous.WritableTurnId.Value,
                        previous.PersistedQuestion, previous.PersistedAnswer, question, answer))
                    {
                        previous.HistoryStale = true;
                        ShowNotice(StaleEditHistory, entry);
                        return false;
                    }
                    searchRevision++;
                }
                catch (Exception error)
                {
                    if (!IsHistoryError(error)) throw;
                    ShowNotice("No se pudo guardar la edición en el historial. Se conservó el intercambio original.", entry);
                    return false;
                }
            }

            var edited = new ReplyVersions(question, answer, previous.Before, previous.ThreadId, previous.WritableTurnId);
            if (!written)
            {
                edited.PersistedQuestion = previous.PersistedQuestion;
                edited.PersistedAnswer = previous.PersistedAnswer;
            }
            entry.Versions = edited;
            entry.QuestionText.Text = question;
            RebuildReplyContext(edited, answer);
            ShowReplyVersion(entry, answer);
            if (!written && previous.ThreadId.HasValue)
                ShowNotice("La edición se aplicó solo en esta sesión. El historial conserva el intercambio guardado.", entry);
            return true;
        }

        private sealed class MessageEditor
        {
            internal readonly LuzEntry Entry;
            internal readonly StackPanel View = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
            internal readonly TextBox Input;
            internal string Question { get { return Input.Text.Trim(); } }
            internal bool HasChange { get { return Question.Length != 0 && Question != Entry.Versions.Question.Trim(); } }

            internal MessageEditor(LuzEntry entry, Action confirm, Action cancel)
            {
                Entry = entry;
                Input = new TextBox { Text = entry.Versions.Question, FontSize = 15, MinHeight = 42, MaxHeight = 125,
                    MinWidth = 160, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Foreground = Ink,
                    CaretBrush = Ink, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Template = InputTemplate() };
                AutomationProperties.SetName(Input, "Editar mensaje enviado");
                AutomationProperties.SetHelpText(Input, "Enter confirma la edición. Mayús + Enter añade una línea. Esc cancela.");
                var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                var apply = MakeMemoryButton("Confirmar edición");
                var back = MakeMemoryButton("Cancelar edición");
                actions.Children.Add(apply);
                actions.Children.Add(back);
                View.Children.Add(new Border { Child = Input, CornerRadius = new CornerRadius(8),
                    Background = BrushOf("#303859"), BorderBrush = PanelEdge, BorderThickness = new Thickness(1) });
                View.Children.Add(actions);
                apply.IsEnabled = false;
                Input.TextChanged += delegate { apply.IsEnabled = HasChange; };
                apply.Click += delegate { confirm(); };
                back.Click += delegate { cancel(); };
                Input.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
                    e.Handled = true;
                    if (!e.IsRepeat && apply.IsEnabled) confirm();
                };
            }
        }
    }
}
