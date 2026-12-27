using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Vega
{
    internal sealed class MemoryResolutionWindow : Window
    {
        internal const string StaleMessage = "Los recuerdos han cambiado. Vuelve a revisar la lista antes de confirmar.";
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly PersonalMemory[] snapshot;
        private readonly TextBox draft = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            MinHeight = 75, MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8) };
        private readonly StackPanel options = new StackPanel();
        private readonly StackPanel matches = new StackPanel();
        private readonly StackPanel preview = new StackPanel { Visibility = Visibility.Collapsed };
        private readonly TextBlock status = Label("");
        private readonly Dictionary<Guid, CheckBox> checks = new Dictionary<Guid, CheckBox>();
        private PersonalMemory source;
        private Guid[] targets;
        private string result;

        internal static bool Save(Window owner, MemoryStore store, string text, PersonalMemory edited = null,
            Func<bool> stillAccepted = null)
        {
            Validate(text);
            var snapshot = store.List();
            if (edited != null)
            {
                var current = Array.Find(snapshot, row => row.Id == edited.Id);
                if (current == null) throw new InvalidOperationException("Este recuerdo ya no está guardado.");
                if (!current.IsReadable) throw new InvalidOperationException("No se pudo leer este recuerdo. Puedes eliminarlo.");
                if (edited.Text != current.Text) throw new InvalidOperationException(StaleMessage);
                if (edited.Text == text) return false;
            }
            if (snapshot.Any(row => Match(row, edited, text) != MemoryMatch.None))
                return new MemoryResolutionWindow(owner, snapshot, text, edited).Apply(store, stillAccepted);

            store.ApplyConfirmedResolution(snapshot, edited == null ? new Guid[0] : new[] { edited.Id }, text);
            return true;
        }

        internal static string Review(Window owner, MemoryStore store)
        {
            var snapshot = store.List();
            var anchors = snapshot.Where(row => row.IsReadable &&
                snapshot.Any(other => Match(other, row, row.Text) != MemoryMatch.None)).ToArray();
            if (anchors.Length == 0) return "No se encontraron duplicados ni contradicciones claras.";
            return new MemoryResolutionWindow(owner, snapshot, anchors[0].Text, anchors[0], anchors).Apply(store)
                ? "Recuerdos revisados y guardados." : null;
        }

        internal static string LengthProblem(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? "El recuerdo no puede estar vacío." :
                text.Length > MemoryStore.MaxTextLength ? "El recuerdo no puede superar " +
                    MemoryStore.MaxTextLength + " unidades UTF-16." : null;
        }

        private static void Validate(string text)
        {
            string problem = LengthProblem(text);
            if (problem != null) throw new ArgumentException(problem);
            try { Utf8.GetByteCount(text); }
            catch (EncoderFallbackException) { throw new ArgumentException("El recuerdo contiene texto no válido."); }
        }

        private static MemoryMatch Match(PersonalMemory row, PersonalMemory source, string text)
        {
            return row.IsReadable && (source == null || row.Id != source.Id)
                ? MemoryComparison.Compare(row.Text, text) : MemoryMatch.None;
        }

        private static string Kind(MemoryMatch match)
        {
            return match == MemoryMatch.Duplicate ? "Duplicado" : "Posible contradicción";
        }

        private MemoryResolutionWindow(Window owner, PersonalMemory[] snapshot, string text, PersonalMemory source,
            PersonalMemory[] anchors = null)
        {
            this.snapshot = snapshot;
            this.source = source;
            bool manual = anchors != null;
            Title = "Revisar recuerdos";
            if (owner.IsVisible) Owner = owner;
            WindowStartupLocation = Owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Topmost = true;
            Width = Math.Min(650, SystemParameters.WorkArea.Width);
            Height = Math.Min(580, SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(330, Width);
            MinHeight = Math.Min(390, Height);
            FontFamily = owner.FontFamily;
            FontSize = 14;
            Background = MemoriesWindow.Field;

            var layout = new DockPanel { Margin = new Thickness(18) };
            var footer = new StackPanel();
            footer.Children.Add(status);
            var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            footer.Children.Add(buttons);
            DockPanel.SetDock(footer, Dock.Bottom);
            layout.Children.Add(footer);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var body = new StackPanel();
            body.Children.Add(options);
            body.Children.Add(preview);
            scroll.Content = body;
            layout.Children.Add(scroll);
            Content = layout;

            AddLine(options, manual ? "Selecciona un recuerdo de la lista para revisar sus coincidencias." :
                "Vega encontró duplicados o posibles contradicciones en este equipo.");
            if (manual)
            {
                var anchor = new ComboBox { ItemsSource = anchors, DisplayMemberPath = "Text", SelectedIndex = 0 };
                AutomationProperties.SetName(anchor, "Recuerdo que se revisa");
                anchor.SelectionChanged += delegate {
                    this.source = (PersonalMemory)anchor.SelectedItem;
                    ResetMatches(this.source.Text);
                };
                options.Children.Add(anchor);
            }
            AddLine(options, "Edita el texto del resultado si quieres redactar una fusión.");
            AutomationProperties.SetName(draft, "Texto del resultado");
            options.Children.Add(draft);
            AddLine(options, "Marca solo las coincidencias que quieras sustituir o fusionar, sean del texto inicial o de un borrador.");
            options.Children.Add(matches);
            ResetMatches(text);

            var cancel = MemoriesWindow.ActionButton("_Cancelar");
            cancel.IsCancel = true;
            buttons.Children.Add(cancel);
            var keep = MemoriesWindow.ActionButton("_Mantener ambos");
            var next = MemoriesWindow.ActionButton("_Ver resultado");
            var back = MemoriesWindow.ActionButton("_Volver");
            var confirm = MemoriesWindow.ActionButton("_Confirmar");
            foreach (var button in new[] { keep, next, back, confirm }) buttons.Children.Add(button);
            Action<bool> showPreview = showing => {
                options.Visibility = keep.Visibility = next.Visibility = showing ? Visibility.Collapsed : Visibility.Visible;
                preview.Visibility = back.Visibility = confirm.Visibility = showing ? Visibility.Visible : Visibility.Collapsed;
                status.Text = "";
                scroll.ScrollToTop();
                (showing ? back : next).Focus();
            };
            back.Click += delegate { showPreview(false); };
            confirm.Click += delegate { DialogResult = true; };
            keep.Click += delegate { if (PreparePreview(manual, true)) showPreview(true); };
            next.Click += delegate { if (PreparePreview(manual, false)) showPreview(true); };
            showPreview(false);
            ContentRendered += delegate { cancel.Focus(); };
        }

        private void ResetMatches(string text)
        {
            checks.Clear();
            matches.Children.Clear();
            draft.Text = text;
            status.Text = "";
            AddMatches(text);
        }

        // Keep the original selections available for a merge even if the draft no longer matches them.
        private bool AddMatches(string text)
        {
            bool added = false;
            foreach (var row in snapshot)
            {
                var match = Match(row, source, text);
                if (match == MemoryMatch.None || checks.ContainsKey(row.Id)) continue;
                var check = new CheckBox { Content = Label(Kind(match) + ": " + row.Text),
                    Margin = new Thickness(0, 3, 0, 3), VerticalContentAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(check, Kind(match) + ": " + row.Text);
                checks.Add(row.Id, check);
                matches.Children.Add(check);
                added = true;
            }
            return added;
        }

        private bool PreparePreview(bool manual, bool keep)
        {
            result = draft.Text;
            targets = null;
            preview.Children.Clear();
            if (manual && keep)
            {
                AddLine(preview, "Todos los recuerdos se conservarán sin cambios.");
                return true;
            }
            try { Validate(result); }
            catch (ArgumentException error) { status.Text = error.Message; return false; }
            if (AddMatches(result))
            {
                status.Text = "El texto del resultado tiene nuevas coincidencias. Revísalas antes de continuar.";
                return false;
            }

            var chosen = keep ? new PersonalMemory[0] : snapshot.Where(row =>
                checks.ContainsKey(row.Id) && checks[row.Id].IsChecked == true).ToArray();
            if (!keep && chosen.Length == 0)
            {
                status.Text = "Marca al menos una coincidencia o elige «Mantener ambos».";
                return false;
            }
            var affected = source == null ? chosen : new[] { source }.Concat(chosen).ToArray();
            if (affected.Length == 1 && affected[0].Text == result)
            {
                AddLine(preview, "No hay cambios que guardar.");
                return true;
            }
            targets = affected.Select(row => row.Id).ToArray();
            if (targets.Length > 1)
                AddLine(preview, "Recuerdos que se eliminarán al confirmar: " + (targets.Length - 1) + ".");
            if (affected.Length == 0) AddLine(preview, "Se añadirá:\n" + result);
            else AddLine(preview, "Se actualizará:\n" + affected[0].Text + "\n\nResultado:\n" + result);
            foreach (var row in affected.Skip(1)) AddLine(preview, "Se eliminará:\n" + row.Text);
            foreach (var row in snapshot.Where(row => !targets.Contains(row.Id)))
            {
                var match = Match(row, source, result);
                if (match != MemoryMatch.None) AddLine(preview, "Se conservará sin cambios (" + Kind(match) + "):\n" + row.Text);
            }
            return true;
        }

        private bool Apply(MemoryStore store, Func<bool> stillAccepted = null)
        {
            if (ShowDialog() != true || targets == null || (stillAccepted != null && !stillAccepted())) return false;
            store.ApplyConfirmedResolution(snapshot, targets, result);
            return true;
        }

        private static TextBlock Label(string text) { return MemoriesWindow.Text(text, 14, MemoriesWindow.Ink); }

        private static void AddLine(Panel panel, string text)
        {
            var line = Label(text);
            line.Margin = new Thickness(0, 4, 0, 8);
            panel.Children.Add(line);
        }
    }
}
