using System;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Vega
{
    internal sealed class HistoryWindow : Window
    {
        private static readonly Brush Ink = BrushOf("#EDF5FF");
        private static readonly Brush Muted = BrushOf("#B7C8E5");
        private static readonly Brush Accent = BrushOf("#9AF4FF");
        private static readonly Brush Field = BrushOf("#0D1327");
        private static readonly Brush Edge = BrushOf("#678EADE5");

        private readonly Overlay overlay;
        private readonly ListBox threads = new ListBox();
        private readonly TextBox transcript = new TextBox();
        private readonly TextBlock status = Text("", 13, Ink);
        private readonly Button resume = ActionButton("_Retomar");
        private readonly Button delete = ActionButton("_Eliminar…");

        public HistoryWindow(Overlay overlay)
        {
            this.overlay = overlay;
            Title = "Historial de Vega";
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
            FontSize = 14;
            var work = SystemParameters.WorkArea;
            Width = Math.Min(650, work.Width);
            Height = Math.Min(680, work.Height);
            MinWidth = Math.Min(330, Width);
            MinHeight = Math.Min(390, Height);
            MaxHeight = work.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            // The chat overlay is topmost; opening history must not dismiss or cancel it.
            Topmost = true;
            Background = new LinearGradientBrush(ColorOf("#162139"), ColorOf("#19172E"), 60);

            var layout = new Grid { Margin = new Thickness(18) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = layout;

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var heading = Text("Historial", 28, Ink);
            heading.FontWeight = FontWeights.SemiBold;
            header.Children.Add(heading);
            header.Children.Add(Text("Guardado en este equipo hasta que lo elimines. Consultar un hilo no lo envía al motor.", 13, Muted));
            layout.Children.Add(header);

            threads.Background = Field;
            threads.Foreground = Ink;
            threads.BorderBrush = Edge;
            threads.Margin = new Thickness(0, 0, 0, 8);
            threads.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(threads, "Hilos guardados");
            ScrollViewer.SetHorizontalScrollBarVisibility(threads, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(threads, ScrollBarVisibility.Auto);
            threads.SelectionChanged += delegate { ReadSelection(); };
            Grid.SetRow(threads, 1);
            layout.Children.Add(threads);

            transcript.IsReadOnly = true;
            transcript.TextWrapping = TextWrapping.Wrap;
            transcript.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            transcript.Background = Field;
            transcript.Foreground = Ink;
            transcript.BorderBrush = Edge;
            transcript.Padding = new Thickness(10);
            AutomationProperties.SetName(transcript, "Conversación guardada completa");
            Grid.SetRow(transcript, 2);
            layout.Children.Add(transcript);

            var footer = new StackPanel();
            status.Margin = new Thickness(0, 8, 0, 0);
            footer.Children.Add(status);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var close = ActionButton("_Cerrar");
            close.Click += delegate { Close(); };
            delete.Click += delegate { DeleteSelection(); };
            resume.Click += delegate { ResumeSelection(); };
            resume.Background = Accent;
            resume.Foreground = Field;
            actions.Children.Add(close);
            actions.Children.Add(delete);
            actions.Children.Add(resume);
            footer.Children.Add(actions);
            Grid.SetRow(footer, 3);
            layout.Children.Add(footer);

            RefreshThreads();
            ContentRendered += delegate { if (threads.Items.Count > 0) threads.Focus(); else close.Focus(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                Close();
            };
        }

        internal void RefreshThreads()
        {
            threads.Items.Clear();
            ReadSelection();
            try
            {
                foreach (var row in overlay.History.ListThreads())
                {
                    string label = row.UpdatedUtc.ToLocalTime().ToString("g") + " · " +
                        (row.FirstQuestion == null ? "Vista previa no disponible" :
                            row.FirstQuestion.Replace('\r', ' ').Replace('\n', ' '));
                    var item = new ListBoxItem { Tag = row.Id, Padding = new Thickness(8, 5, 8, 5),
                        Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis } };
                    AutomationProperties.SetName(item, label);
                    threads.Items.Add(item);
                }
                status.Text = threads.Items.Count == 0
                    ? "No hay hilos guardados. Activa «Guardar historial» en «Configuración…» para guardar futuros intercambios."
                    : "Selecciona un hilo para leerlo completo.";
            }
            catch (Exception error)
            {
                if (!Overlay.IsHistoryError(error)) throw;
                status.Text = "No se pudo leer el historial. Revisa el acceso a la carpeta de Vega y vuelve a abrir esta ventana.";
            }
        }

        private void ReadSelection()
        {
            transcript.Clear();
            resume.IsEnabled = false;
            var item = threads.SelectedItem as ListBoxItem;
            delete.IsEnabled = item != null;
            if (item == null) return;
            try
            {
                var thread = overlay.History.ReadThread((Guid)item.Tag);
                if (thread == null) { status.Text = "Este hilo ya no está en el historial."; return; }
                var body = new StringBuilder();
                body.Append(thread.Provider).Append(" · ").AppendLine(thread.ModelId);
                foreach (var turn in thread.Turns)
                    body.AppendLine().AppendLine("Pregunta").AppendLine(turn.Item1)
                        .AppendLine("Respuesta").AppendLine(turn.Item2);
                transcript.Text = body.ToString();
                transcript.ScrollToHome();
                resume.IsEnabled = true;
                status.Text = "Retomar reemplaza la conversación activa y no envía ninguna pregunta.";
            }
            catch (Exception error)
            {
                if (!Overlay.IsHistoryError(error)) throw;
                status.Text = "No se pudo leer este hilo. Revisa el historial y vuelve a intentarlo.";
            }
        }

        private void ResumeSelection()
        {
            var item = threads.SelectedItem as ListBoxItem;
            if (item == null) return;
            try
            {
                status.Text = overlay.ResumeThread((Guid)item.Tag) ??
                    "Hilo retomado. La próxima pregunta a Vega usará su contexto reciente.";
            }
            catch (Exception error)
            {
                if (!Overlay.IsHistoryError(error)) throw;
                status.Text = "No se pudo retomar este hilo. La conversación activa no cambió.";
            }
        }

        private void DeleteSelection()
        {
            var item = threads.SelectedItem as ListBoxItem;
            if (item == null || MessageBox.Show(this,
                "¿Eliminar este hilo y todos sus intercambios? Esta acción no se puede deshacer desde Vega.",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try
            {
                bool removed = overlay.DeleteThread((Guid)item.Tag);
                threads.Items.Remove(item);
                status.Text = removed ? "Hilo eliminado." : "Este hilo ya no está en el historial.";
                threads.Focus();
            }
            catch (Exception error)
            {
                if (!Overlay.IsHistoryError(error)) throw;
                status.Text = "No se pudo eliminar este hilo. Revisa el acceso a la carpeta de Vega y vuelve a intentarlo.";
            }
        }

        private static TextBlock Text(string text, double size, Brush color)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap };
        }

        private static Button ActionButton(string name)
        {
            return new Button { Content = name, MinHeight = 38, Padding = new Thickness(14, 5, 14, 5),
                Margin = new Thickness(8, 6, 0, 0) };
        }

        private static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        private static Brush BrushOf(string hex) { return new SolidColorBrush(ColorOf(hex)); }
    }
}
