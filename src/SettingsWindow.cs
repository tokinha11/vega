using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;

namespace Vega
{
    internal sealed class SettingsWindow : Window
    {
        private static readonly Brush Ink = BrushOf("#EDF5FF");
        private static readonly Brush Muted = BrushOf("#B7C8E5");
        private static readonly Brush Accent = BrushOf("#9AF4FF");
        private static readonly Brush Edge = BrushOf("#678EADE5");
        private static readonly Brush Field = BrushOf("#0D1327");

        private readonly SettingsStore store;
        private readonly ChatSettings initialSettings;
        private readonly TextBox name;
        private readonly TextBox style;
        private readonly ComboBox provider;
        private readonly TextBox magnitude;
        private readonly TextBox ollama;
        private readonly CheckBox saveHistory;
        private readonly CheckBox useMemories;
        private readonly CheckBox suggestMemories;
        private readonly TextBox embeddingModel;
        private readonly CheckBox embeddedSearch;
        private readonly CheckBox autoSearch;

        public event Action<ChatSettings, ChatSettings> Saved;

        public static SettingsWindow CreateForCurrentUser()
        {
            SettingsStore store;
            ChatSettings settings;
            try
            {
                store = SettingsStore.ForCurrentUser();
                settings = store.Load();
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException || error is XmlException)) throw;
                MessageBox.Show("No se pudo leer la configuración. No se modificó ningún dato. Revisa el archivo de configuración y vuelve a intentarlo.",
                    "Configuración de Vega", MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
            return new SettingsWindow(store, settings);
        }

        private SettingsWindow(SettingsStore store, ChatSettings settings)
        {
            this.store = store;
            initialSettings = settings;
            Title = "Configuración de Vega";
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
            FontSize = 14;
            Width = Math.Min(560, SystemParameters.WorkArea.Width);
            MinWidth = Math.Min(320, Width);
            MaxHeight = SystemParameters.WorkArea.Height;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new LinearGradientBrush(ColorOf("#162139"), ColorOf("#19172E"), 60);
            UseLayoutRounding = true;

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition());
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = layout;
            var form = new StackPanel { Margin = new Thickness(22, 18, 22, 12) };
            form.Children.Add(new TextBlock { Text = "VEGA · SINGULARITY", FontFamily = new FontFamily("Consolas"),
                FontSize = 12, Foreground = Accent, Margin = new Thickness(0, 0, 0, 4) });
            var heading = Text("Configuración", 28, Ink);
            heading.FontWeight = FontWeights.SemiBold;
            form.Children.Add(heading);
            form.Children.Add(Text("Personaliza tu asistente y elige qué motor local responderá.", 14, Muted));

            var identity = AddSection(form, "Identidad");
            name = Input(settings.AssistantName);
            AddField(identity, "_Nombre del asistente", name, null);
            style = Input(settings.ResponseStyle);
            style.AcceptsReturn = true;
            style.TextWrapping = TextWrapping.Wrap;
            style.MinLines = 2;
            style.MaxLines = 5;
            style.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            AddField(identity, "Estilo de _respuesta", style, "Describe el tono y la forma de responder.");

            var engine = AddSection(form, "Motor local");
            provider = new ComboBox { MinHeight = 32, Padding = new Thickness(8, 3, 8, 3) };
            provider.Items.Add(ChatProvider.Magnitude);
            provider.Items.Add(ChatProvider.Ollama);
            provider.SelectedItem = settings.Provider;
            AddField(engine, "_Motor activo", provider, "Solo se usará el identificador del motor activo.");
            magnitude = Input(settings.MagnitudeModelId);
            ollama = Input(settings.OllamaModelId);
            AddField(engine, "ID de modelo en Ma_gnitude", magnitude, "Pega el ID exacto que muestra Magnitude.");
            AddField(engine, "ID de modelo en _Ollama", ollama, "Copia el nombre exacto de «ollama list», incluida la etiqueta si aparece.");
            var emptyHelp = Text("¿Aún no descargaste un modelo? Puedes dejar su ID en blanco y guardar.", 13, Muted);
            emptyHelp.Margin = new Thickness(0, 10, 0, 0);
            engine.Children.Add(emptyHelp);

            var history = AddSection(form, "Historial");
            const string historyHelp = "Solo guarda en este equipo los intercambios completados a partir de la activación. "
                + "Los hilos se conservan hasta que los elimines manualmente desde el historial.";
            saveHistory = new CheckBox { Content = "Guardar _historial", IsChecked = settings.SaveHistory,
                Foreground = Ink, MinHeight = 32, Margin = new Thickness(0, 4, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(saveHistory, "Guardar historial");
            AutomationProperties.SetHelpText(saveHistory, historyHelp);
            history.Children.Add(saveHistory);
            history.Children.Add(Text(historyHelp, 12, Muted));

            var memories = AddSection(form, "Recuerdos personales");
            const string memoriesHelp = "Comparte todos tus recuerdos guardados con el motor local seleccionado en cada pregunta, "
                + "incluso si cambias de motor o empiezas una conversación nueva.";
            useMemories = new CheckBox { Content = "_Usar recuerdos", IsChecked = settings.UseMemories,
                Foreground = Ink, MinHeight = 32, Margin = new Thickness(0, 4, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(useMemories, "Usar recuerdos");
            AutomationProperties.SetHelpText(useMemories, memoriesHelp);
            memories.Children.Add(useMemories);
            memories.Children.Add(Text(memoriesHelp, 12, Muted));

            const string suggestionsHelp = "Después de responder, Vega puede sugerir frases como «Prefiero respuestas breves». "
                + "Las detecta en este equipo sin otra consulta al modelo. Solo las guarda como recuerdos si aceptas.";
            suggestMemories = new CheckBox { Content = "_Sugerir recuerdos", IsChecked = settings.SuggestMemories,
                Foreground = Ink, MinHeight = 32, Margin = new Thickness(0, 4, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(suggestMemories, "Sugerir recuerdos");
            AutomationProperties.SetHelpText(suggestMemories, suggestionsHelp);
            memories.Children.Add(suggestMemories);
            memories.Children.Add(Text(suggestionsHelp, 12, Muted));

            var semanticSearch = AddSection(form, "Búsqueda semántica");
            bool useEmbedded = settings.EmbeddingModel == SemanticSearch.EmbeddedModel;
            const string embeddedHelp = "Al guardar, Vega indexará tus recuerdos e historial en segundo plano con la CPU, incluso sin búsqueda automática. "
                + "El índice cifrado se conserva al desactivar esta opción. Requiere instalar EmbeddingGemma; no usa Ollama.";
            embeddedSearch = new CheckBox { Content = "Usar Embedding_Gemma local (CPU)", IsChecked = useEmbedded,
                Foreground = Ink, MinHeight = 32, Margin = new Thickness(0, 4, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(embeddedSearch, "Usar EmbeddingGemma local (CPU)");
            AutomationProperties.SetHelpText(embeddedSearch, embeddedHelp);
            semanticSearch.Children.Add(embeddedSearch);
            semanticSearch.Children.Add(Text(embeddedHelp, 12, Muted));
            embeddingModel = Input(useEmbedded ? "" : settings.EmbeddingModel);
            embeddingModel.IsEnabled = !useEmbedded;
            embeddedSearch.Checked += delegate { embeddingModel.IsEnabled = false; };
            embeddedSearch.Unchecked += delegate { embeddingModel.IsEnabled = true; };
            AddField(semanticSearch, "Modelo de _embeddings en Ollama", embeddingModel,
                "Si no eliges EmbeddingGemma, la búsqueda usa Ollama local, incluso si chateas con Magnitude. "
                + "Indica un modelo de embeddings ya instalado; Vega no lo descarga automáticamente.");
            const string autoSearchHelp = "Desactivada por defecto. Al activarla, autorizas procesar recuerdos e historial guardados aunque «Guardar historial» "
                + "y «Usar recuerdos» estén desactivados. En lugar de todos los recuerdos, Vega envía solo fragmentos relevantes al chat local activo.";
            autoSearch = new CheckBox { Content = "Activar _búsqueda automática", IsChecked = settings.AutoSearch,
                Foreground = Ink, MinHeight = 32, Margin = new Thickness(0, 4, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(autoSearch, "Activar búsqueda automática");
            AutomationProperties.SetHelpText(autoSearch, autoSearchHelp);
            semanticSearch.Children.Add(autoSearch);
            semanticSearch.Children.Add(Text(autoSearchHelp, 12, Muted));

            var footer = new StackPanel { Margin = new Thickness(22, 0, 22, 12) };
            footer.Children.Add(Text("Los cambios solo se aplican al guardar.", 12, Muted));
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var save = new Button { Content = "_Guardar", IsDefault = true, MinHeight = 38, Padding = new Thickness(16, 5, 16, 5),
                Foreground = Field, Background = Accent, Margin = new Thickness(8, 6, 0, 0) };
            var cancel = new Button { Content = "_Cancelar", MinHeight = 38, Padding = new Thickness(16, 5, 16, 5),
                Margin = new Thickness(0, 6, 0, 0) };
            cancel.Click += delegate { Close(); };
            save.Click += delegate { Save(); };
            actions.Children.Add(cancel);
            actions.Children.Add(save);
            footer.Children.Add(actions);
            layout.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false });
            Grid.SetRow(footer, 1);
            layout.Children.Add(footer);

            ContentRendered += delegate { name.Focus(); };
            KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                Close();
            };
        }

        private void Save()
        {
            bool useEmbedded = embeddedSearch.IsChecked == true;
            if (!useEmbedded && embeddingModel.Text == SemanticSearch.EmbeddedModel)
            {
                MessageBox.Show(this, "Para activar el modelo integrado, marca «Usar EmbeddingGemma local (CPU)».",
                    Title, MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            ChatSettings saved;
            try
            {
                saved = new ChatSettings(name.Text, style.Text, (ChatProvider)provider.SelectedItem,
                    magnitude.Text, ollama.Text, saveHistory.IsChecked == true, useMemories.IsChecked == true,
                    suggestMemories.IsChecked == true, useEmbedded ? SemanticSearch.EmbeddedModel : embeddingModel.Text,
                    autoSearch.IsChecked == true);
                store.Save(saved);
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException || error is ArgumentException || error is XmlException)) throw;
                MessageBox.Show(this, "No se pudo guardar la configuración. Tus cambios siguen en esta ventana. Revisa los campos y los permisos de la carpeta de Vega y vuelve a intentarlo.",
                    Title, MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if (Saved != null) Saved(initialSettings, saved);
            Close();
        }

        private static StackPanel AddSection(StackPanel form, string title)
        {
            var section = new StackPanel();
            var heading = Text(title, 17, Ink);
            heading.FontWeight = FontWeights.SemiBold;
            section.Children.Add(heading);
            form.Children.Add(new Border { Background = Field, BorderBrush = Edge, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14), Padding = new Thickness(14), Margin = new Thickness(0, 12, 0, 0), Child = section });
            return section;
        }

        private static void AddField(StackPanel section, string text, Control input, string help)
        {
            var label = new Label { Content = text, Target = input, Foreground = Ink, Padding = new Thickness(0, 7, 0, 3) };
            AutomationProperties.SetLabeledBy(input, label);
            section.Children.Add(label);
            section.Children.Add(input);
            if (help == null) return;
            AutomationProperties.SetHelpText(input, help);
            var hint = Text(help, 12, Muted);
            hint.Margin = new Thickness(0, 3, 0, 0);
            section.Children.Add(hint);
        }

        private static TextBox Input(string value)
        {
            var input = new TextBox { Text = value, MinHeight = 32, Padding = new Thickness(8, 5, 8, 5),
                Background = BrushOf("#162139"), Foreground = Ink, CaretBrush = Ink, BorderBrush = Edge };
            input.GotKeyboardFocus += delegate { input.BorderBrush = Accent; };
            input.LostKeyboardFocus += delegate { input.BorderBrush = Edge; };
            return input;
        }

        private static TextBlock Text(string text, double size, Brush color)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap };
        }

        private static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        private static Brush BrushOf(string hex) { return new SolidColorBrush(ColorOf(hex)); }
    }
}
