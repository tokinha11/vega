using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Vega
{
    internal sealed class MemoriesWindow : Window
    {
        internal static readonly Brush Ink = BrushOf("#EDF5FF");
        private static readonly Brush Muted = BrushOf("#B7C8E5");
        private static readonly Brush Accent = BrushOf("#9AF4FF");
        internal static readonly Brush Field = BrushOf("#0D1327");
        private static readonly Brush Edge = BrushOf("#678EADE5");

        private readonly MemoryStore store;
        private readonly ListBox memories = new ListBox();
        private readonly TextBox editor = new TextBox();
        private readonly TextBlock status = Text("", 13, Ink);
        private readonly Button edit = ActionButton("_Editar");
        private readonly Button delete = ActionButton("_Eliminar…");
        private readonly Button cancel = ActionButton("_Cancelar");
        private readonly Button review = ActionButton("_Revisar…");
        private bool editing;

        public MemoriesWindow(MemoryStore store)
        {
            this.store = store;
            Title = "Recuerdos de Vega";
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
            FontSize = 14;
            var work = SystemParameters.WorkArea;
            Width = Math.Min(650, work.Width);
            Height = Math.Min(540, work.Height);
            MinWidth = Math.Min(330, Width);
            MinHeight = Math.Min(390, Height);
            MaxHeight = work.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            Topmost = true;
            Background = new LinearGradientBrush(ColorOf("#162139"), ColorOf("#19172E"), 60);

            var layout = new Grid { Margin = new Thickness(18) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = layout;

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var heading = Text("Recuerdos", 28, Ink);
            heading.FontWeight = FontWeights.SemiBold;
            header.Children.Add(heading);
            header.Children.Add(Text("Guardados en este equipo. Gestionarlos aquí no los envía al motor.", 13, Muted));
            layout.Children.Add(header);

            memories.Background = editor.Background = Field;
            memories.Foreground = editor.Foreground = Ink;
            memories.BorderBrush = editor.BorderBrush = Edge;
            memories.Margin = new Thickness(0, 0, 0, 8);
            memories.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(memories, "Recuerdos guardados");
            ScrollViewer.SetHorizontalScrollBarVisibility(memories, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(memories, ScrollBarVisibility.Auto);
            memories.SelectionChanged += delegate { ReadSelection(); };
            Grid.SetRow(memories, 1);
            layout.Children.Add(memories);

            editor.AcceptsReturn = true;
            editor.TextWrapping = TextWrapping.Wrap;
            editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            editor.Padding = new Thickness(10);
            AutomationProperties.SetName(editor, "Texto del recuerdo");
            Grid.SetRow(editor, 2);
            layout.Children.Add(editor);

            var footer = new StackPanel();
            status.Margin = new Thickness(0, 8, 0, 0);
            footer.Children.Add(status);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var close = ActionButton("_Cerrar");
            close.Click += delegate { Close(); };
            delete.Click += delegate { DeleteSelection(); };
            cancel.Click += delegate { CancelEdit(); };
            edit.Click += delegate { EditSelection(); };
            edit.Background = Accent;
            edit.Foreground = Field;
            review.SetBinding(IsEnabledProperty, new Binding("IsEnabled") { Source = memories });
            review.Click += delegate { ReviewMemories(); };
            actions.Children.Add(close);
            actions.Children.Add(review);
            actions.Children.Add(delete);
            actions.Children.Add(cancel);
            actions.Children.Add(edit);
            footer.Children.Add(actions);
            Grid.SetRow(footer, 3);
            layout.Children.Add(footer);

            RefreshMemories();
            ContentRendered += delegate { if (memories.Items.Count > 0) memories.Focus(); else close.Focus(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                if (editing) CancelEdit(); else Close();
            };
        }

        internal void RefreshMemories(string feedback = null)
        {
            if (editing) return;
            Guid? selected = Selection == null ? (Guid?)null : Selection.Id;
            memories.Items.Clear();
            ReadSelection();
            try
            {
                foreach (var row in store.List())
                {
                    string label = row.IsReadable ? row.Text.Replace('\r', ' ').Replace('\n', ' ') : "Recuerdo no legible";
                    var item = new ListBoxItem { Tag = row.Id, DataContext = row, Padding = new Thickness(8, 5, 8, 5),
                        Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis } };
                    AutomationProperties.SetName(item, label);
                    memories.Items.Add(item);
                    if (row.Id == selected) memories.SelectedItem = item;
                }
                if (Selection == null) ReadSelection();
                if (feedback != null) status.Text = feedback;
            }
            catch (Exception error)
            {
                if (!MemoryStore.IsStorageError(error)) throw;
                status.Text = "No se pudieron leer los recuerdos. Revisa el acceso a la carpeta de Vega y vuelve a abrir esta ventana.";
            }
        }

        private PersonalMemory Selection
        {
            get
            {
                var item = memories.SelectedItem as ListBoxItem;
                return item == null ? null : (PersonalMemory)item.DataContext;
            }
        }

        private void ReadSelection()
        {
            var selected = Selection;
            editor.Text = selected == null ? "" : selected.Text ?? "";
            editor.ScrollToHome();
            SetEditing(false);
            status.Text = selected == null
                ? (memories.Items.Count == 0 ? "No hay recuerdos guardados." : "Selecciona un recuerdo para leerlo completo.")
                : (!selected.IsReadable ? "No se pudo leer este recuerdo. Puedes eliminarlo." : "Puedes editar o eliminar este recuerdo.");
        }

        private void SetEditing(bool value)
        {
            editing = value;
            memories.IsEnabled = !editing;
            editor.IsReadOnly = !editing;
            cancel.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            edit.Content = editing ? "_Guardar" : "_Editar";
            edit.IsEnabled = Selection != null && Selection.IsReadable;
            delete.IsEnabled = !editing && Selection != null;
        }

        private void CancelEdit()
        {
            ReadSelection();
            edit.Focus();
        }

        private void EditSelection()
        {
            var selected = Selection;
            if (selected == null || !selected.IsReadable) return;
            if (!editing)
            {
                SetEditing(true);
                status.Text = "Edita el texto y elige «Guardar» para aplicar el cambio.";
                editor.Focus();
                return;
            }
            try
            {
                bool saved = MemoryResolutionWindow.Save(this, store, editor.Text, selected);
                if (!saved && editor.Text != selected.Text) return;
                FinishEdit(saved ? "Recuerdo guardado." : "No se guardó ningún cambio.");
            }
            catch (ArgumentException error) { status.Text = error.Message; }
            catch (InvalidDataException error) { FinishEdit(error.Message); }
            catch (InvalidOperationException error) { FinishEdit(error.Message); }
            catch (Exception error)
            {
                if (!MemoryStore.IsStorageError(error)) throw;
                status.Text = "No se pudo guardar el recuerdo. Revisa el acceso a la carpeta de Vega y vuelve a intentarlo.";
            }
        }

        private void FinishEdit(string feedback)
        {
            SetEditing(false);
            RefreshMemories(feedback);
            memories.Focus();
        }

        private void ReviewMemories()
        {
            if (editing) return;
            try
            {
                string feedback = MemoryResolutionWindow.Review(this, store);
                if (feedback != null) RefreshMemories(feedback);
            }
            catch (InvalidOperationException error) { RefreshMemories(error.Message); }
            catch (Exception error)
            {
                if (!MemoryStore.IsStorageError(error)) throw;
                status.Text = "No se pudieron revisar los recuerdos. Revisa el acceso a la carpeta de Vega.";
            }
        }

        private void DeleteSelection()
        {
            var selected = Selection;
            if (editing || selected == null || MessageBox.Show(this,
                "¿Eliminar este recuerdo? Esta acción no se puede deshacer desde Vega.",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try
            {
                bool removed = store.Delete(selected.Id);
                RefreshMemories(removed ? "Recuerdo eliminado." : "Este recuerdo ya no está guardado.");
                memories.Focus();
            }
            catch (Exception error)
            {
                if (!MemoryStore.IsStorageError(error)) throw;
                status.Text = "No se pudo eliminar el recuerdo. Revisa el acceso a la carpeta de Vega y vuelve a intentarlo.";
            }
        }

        internal static TextBlock Text(string text, double size, Brush color)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap };
        }

        internal static Button ActionButton(string name)
        {
            return new Button { Content = name, MinHeight = 38, Padding = new Thickness(14, 5, 14, 5),
                Margin = new Thickness(8, 6, 0, 0) };
        }

        private static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        private static Brush BrushOf(string hex) { return new SolidColorBrush(ColorOf(hex)); }
    }
}
