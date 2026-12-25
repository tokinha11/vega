using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;

namespace Vega
{
    internal sealed class SearchWindow : Window
    {
        private readonly TextBox query = new TextBox();
        private readonly TextBox results = new TextBox { IsReadOnly = true };
        private readonly TextBlock disclosure = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            Text = "Leyendo la configuración de búsqueda…" };
        private readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly Button search = new Button { Content = "_Buscar", IsDefault = true };
        private CancellationTokenSource pending;
        private string disclosedModel;

        internal SearchWindow() : this(() => SettingsStore.ForCurrentUser().Load(), (model, text, token) =>
            SemanticSearch.FindAsync(new LocalChat(), MemoryStore.ForCurrentUser(), HistoryStore.ForCurrentUser(), model, text, false, token)) { }

        internal SearchWindow(Func<ChatSettings> loadSettings, Func<string, string, CancellationToken, Task<string[]>> find)
        {
            Title = "Buscar en memoria de Vega";
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
            FontSize = 14;
            var work = SystemParameters.WorkArea;
            Width = Math.Min(650, work.Width);
            Height = Math.Min(540, work.Height);
            MinWidth = Math.Min(330, Width);
            MinHeight = Math.Min(390, Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            Topmost = true;
            Background = BrushOf("#162139");
            Foreground = BrushOf("#EDF5FF");

            var layout = new DockPanel { Margin = new Thickness(18) };
            Content = layout;
            var header = new StackPanel();
            header.Children.Add(new TextBlock { Text = "Buscar en memoria", FontSize = 28, FontWeight = FontWeights.SemiBold });
            header.Children.Add(disclosure);
            search.IsEnabled = query.IsEnabled = false;
            AutomationProperties.SetName(query, "Consulta de búsqueda");
            header.Children.Add(query);
            DockPanel.SetDock(header, Dock.Top);
            layout.Children.Add(header);

            var footer = new StackPanel();
            status.Margin = new Thickness(0, 8, 0, 0);
            footer.Children.Add(status);
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var close = new Button { Content = "_Cerrar", MinHeight = 38, Padding = new Thickness(14, 5, 14, 5) };
            search.MinHeight = close.MinHeight;
            search.Padding = close.Padding;
            search.Margin = new Thickness(8, 0, 0, 0);
            search.Background = BrushOf("#9AF4FF");
            actions.Children.Add(close);
            actions.Children.Add(search);
            footer.Children.Add(actions);
            DockPanel.SetDock(footer, Dock.Bottom);
            layout.Children.Add(footer);

            results.TextWrapping = TextWrapping.Wrap;
            results.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            results.Margin = new Thickness(0, 8, 0, 0);
            foreach (var box in new[] { query, results })
            {
                box.Background = BrushOf("#0D1327");
                box.Foreground = Foreground;
                box.BorderBrush = BrushOf("#678EADE5");
                box.Padding = new Thickness(8);
            }
            AutomationProperties.SetName(results, "Resultados de búsqueda");
            layout.Children.Add(results);

            ContentRendered += async delegate { await SearchAsync(false, loadSettings, find); if (IsVisible) query.Focus(); };
            search.Click += async delegate { await SearchAsync(true, loadSettings, find); };
            close.Click += delegate { Close(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                Close();
            };
            Closed += delegate { if (pending != null) pending.Cancel(); };
        }

        private async Task SearchAsync(bool submit, Func<ChatSettings> loadSettings,
            Func<string, string, CancellationToken, Task<string[]>> find)
        {
            if (pending != null) return;
            string text = query.Text;
            results.Clear();
            if (submit && string.IsNullOrWhiteSpace(text)) { status.Text = "Escribe una consulta."; return; }

            pending = new CancellationTokenSource();
            var token = pending.Token;
            search.IsEnabled = query.IsEnabled = false;
            status.Text = "";
            bool readingSettings = true;
            try
            {
                string model = await Task.Run(() => loadSettings().EmbeddingModel, token);
                token.ThrowIfCancellationRequested();
                readingSettings = false;
                bool changed = model != disclosedModel;
                if (changed) Disclose(model);
                if (string.IsNullOrWhiteSpace(model))
                {
                    status.Text = "Elige un modelo de embeddings en «Configuración…».";
                    return;
                }
                if (!submit) return;
                // Do not process a query under settings the user has not seen.
                if (changed)
                {
                    status.Text = "Cambió la configuración de búsqueda. Revisa el aviso y vuelve a buscar.";
                    return;
                }
                status.Text = "Buscando en recuerdos e historial…";
                var matches = await find(model, text, token);
                token.ThrowIfCancellationRequested();
                results.Text = string.Join("\n\n", matches);
                results.ScrollToHome();
                status.Text = matches.Length == 0 ? "No se encontraron coincidencias relevantes." : "Búsqueda completada.";
            }
            catch (OperationCanceledException) { if (!token.IsCancellationRequested) throw; }
            catch (InvalidOperationException error) { status.Text = error.Message; }
            catch (Exception error)
            {
                if (!MemoryStore.IsStorageError(error) && !Overlay.IsHistoryError(error) && !(error is XmlException)) throw;
                if (readingSettings)
                {
                    disclosedModel = null;
                    disclosure.Text = "No se pudo comprobar cómo se procesaría tu consulta.";
                }
                status.Text = "No se pudo leer la configuración, los recuerdos o el historial de Vega.";
            }
            finally
            {
                pending.Dispose();
                pending = null;
                if (!token.IsCancellationRequested) search.IsEnabled = query.IsEnabled = true;
            }
        }

        internal static bool IsOllamaModel(string model)
        {
            return !string.IsNullOrWhiteSpace(model) && model != SemanticSearch.EmbeddedModel;
        }

        private void Disclose(string model)
        {
            disclosedModel = model;
            const string purpose = "El historial puede incluir datos que no guardaste como recuerdos. La consulta no se añade al chat ni al historial.";
            if (string.IsNullOrWhiteSpace(model))
                disclosure.Text = "No hay un modelo de embeddings configurado.";
            else if (model == SemanticSearch.EmbeddedModel)
                disclosure.Text = "EmbeddingGemma procesa tu consulta y fragmentos de tus recuerdos e historial guardado "
                    + "en la CPU de este equipo, sin enviarlos a Ollama. " + purpose;
            else
                disclosure.Text = "Tu consulta y fragmentos de tus recuerdos e historial guardado se envían a Ollama en este equipo. "
                    + purpose + " Usa un servidor local de confianza.";
        }

        private static Brush BrushOf(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
    }
}
