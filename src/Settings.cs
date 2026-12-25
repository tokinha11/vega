using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace Vega
{
    internal enum ChatProvider
    {
        Magnitude,
        Ollama
    }

    internal sealed class ChatSettings
    {
        public ChatSettings(string assistantName, string responseStyle, ChatProvider provider,
            string magnitudeModelId, string ollamaModelId, bool saveHistory = false, bool useMemories = false,
            bool suggestMemories = false, string embeddingModel = null, bool autoSearch = false)
        {
            AssistantName = string.IsNullOrWhiteSpace(assistantName) ? "Vega" : assistantName;
            ResponseStyle = string.IsNullOrWhiteSpace(responseStyle) ? "Clara, cercana y concisa" : responseStyle;
            Provider = provider;
            MagnitudeModelId = string.IsNullOrWhiteSpace(magnitudeModelId) ? "" : magnitudeModelId;
            OllamaModelId = string.IsNullOrWhiteSpace(ollamaModelId) ? "" : ollamaModelId;
            SaveHistory = saveHistory;
            UseMemories = useMemories;
            SuggestMemories = suggestMemories;
            EmbeddingModel = string.IsNullOrWhiteSpace(embeddingModel) ? "" : embeddingModel;
            AutoSearch = autoSearch;
        }

        public string AssistantName { get; private set; }
        public string ResponseStyle { get; private set; }
        public ChatProvider Provider { get; private set; }
        public string MagnitudeModelId { get; private set; }
        public string OllamaModelId { get; private set; }
        public bool SaveHistory { get; private set; }
        public bool UseMemories { get; private set; }
        public bool SuggestMemories { get; private set; }
        public string EmbeddingModel { get; private set; }
        public bool AutoSearch { get; private set; }
        public string ModelId { get { return Provider == ChatProvider.Ollama ? OllamaModelId : MagnitudeModelId; } }
        public string SystemPrompt { get { return "Eres " + AssistantName + ".\nEstilo de respuesta: " + ResponseStyle; } }
    }

    internal sealed class SettingsStore
    {
        private const string EmbeddedModel = "vega://embeddinggemma";
        private const string EmbeddedOptInElement = "useEmbeddedEmbeddings";
        private readonly string path;

        public SettingsStore(string path)
        {
            this.path = Path.GetFullPath(path);
        }

        public static SettingsStore ForCurrentUser()
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrEmpty(folder)) throw new IOException("No se encontró la carpeta de datos del usuario.");
            return new SettingsStore(Path.Combine(folder, "Vega", "settings.xml"));
        }

        public ChatSettings Load()
        {
            XElement root;
            try
            {
                using (var stream = File.OpenRead(path))
                using (var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                    root = XElement.Load(reader, LoadOptions.PreserveWhitespace);
            }
            catch (FileNotFoundException) { return Defaults(); }
            catch (DirectoryNotFoundException) { return Defaults(); }

            var provider = (string)root.Element("provider");
            if (root.Name != "settings" || (provider != "Magnitude" && provider != "Ollama"))
                throw new XmlException("El archivo de configuración de Vega no es válido.");

            bool enabled;
            var history = root.Element("saveHistory");
            var saveHistory = history != null && !history.HasElements && bool.TryParse(history.Value, out enabled) && enabled;
            var memories = root.Element("useMemories");
            var useMemories = memories != null && !memories.HasElements && bool.TryParse(memories.Value, out enabled) && enabled;
            var suggestions = root.Element("suggestMemories");
            var suggestMemories = suggestions != null && !suggestions.HasElements && bool.TryParse(suggestions.Value, out enabled) && enabled;
            var search = root.Element("autoSearch");
            var autoSearch = search != null && !search.HasElements && bool.TryParse(search.Value, out enabled) && enabled;
            var embedded = root.Element(EmbeddedOptInElement);
            var useEmbedded = embedded != null && !embedded.HasElements && bool.TryParse(embedded.Value, out enabled) && enabled;
            var embeddingModel = (string)root.Element("embeddingModel");
            // Legacy Ollama model text cannot authorize local indexing.
            if (useEmbedded) embeddingModel = EmbeddedModel;
            else if (embeddingModel == EmbeddedModel) embeddingModel = "";
            return new ChatSettings((string)root.Element("assistantName"), (string)root.Element("responseStyle"),
                provider == "Ollama" ? ChatProvider.Ollama : ChatProvider.Magnitude,
                (string)root.Element("magnitudeModelId"), (string)root.Element("ollamaModelId"), saveHistory, useMemories,
                suggestMemories, embeddingModel, autoSearch);
        }

        public void Save(ChatSettings settings)
        {
            var useEmbedded = settings.EmbeddingModel == EmbeddedModel;
            var root = new XElement("settings",
                new XElement("assistantName", settings.AssistantName),
                new XElement("responseStyle", settings.ResponseStyle),
                new XElement("provider", settings.Provider),
                new XElement("magnitudeModelId", settings.MagnitudeModelId),
                new XElement("ollamaModelId", settings.OllamaModelId),
                new XElement("saveHistory", settings.SaveHistory),
                new XElement("useMemories", settings.UseMemories),
                new XElement("suggestMemories", settings.SuggestMemories),
                new XElement("embeddingModel", useEmbedded ? "" : settings.EmbeddingModel),
                useEmbedded ? new XElement(EmbeddedOptInElement, true) : null,
                new XElement("autoSearch", settings.AutoSearch));

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var writer = XmlWriter.Create(temporary, new XmlWriterSettings { NewLineHandling = NewLineHandling.Entitize }))
                    root.Save(writer);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static ChatSettings Defaults()
        {
            return new ChatSettings(null, null, ChatProvider.Magnitude, null, null);
        }
    }
}
