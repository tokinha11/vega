using System;
using System.IO;
using Vega;

internal static class SettingsTests
{
    private const string EmbeddedModel = "vega://embeddinggemma";

    private static int Main(string[] args)
    {
        var path = Path.Combine(args[0], "Vega", "settings.xml");
        int failed = 0;
        failed += Run("first-run defaults", delegate { FirstRun(path); });
        failed += Run("existing settings without a history preference stay off", delegate { ExistingSettings(path, ""); });
        failed += Run("invalid history preference stays off", delegate { ExistingSettings(path, "<saveHistory>yes</saveHistory>"); });
        failed += Run("history opt-in and opt-out survive reopening", delegate { SaveHistory(path); });
        failed += Run("legacy and invalid memories preferences stay off", delegate { InvalidMemories(path); });
        failed += Run("memories opt-in is independent and survives engine changes", delegate { UseMemories(path); });
        failed += Run("identity and model IDs round-trip for both engines", delegate { RoundTrip(path); });
        failed += Run("selected engine can have no model", delegate { NoModel(path); });
        failed += Run("system prompt uses the configured name and style", SystemPrompt);
        failed += Run("suggestions opt-in round-trips independently", delegate { SuggestMemories(path); });
        failed += Run("semantic search settings round-trip independently", delegate { SemanticSearch(path); });
        failed += Run("legacy embedding model collision does not opt in", delegate { LegacyEmbeddedModel(path); });
        failed += Run("explicit embedded opt-in survives reopening", delegate { EmbeddedOptIn(path); });
        Console.WriteLine("{0} passed, {1} failed", 13 - failed, failed);
        return failed == 0 ? 0 : 1;
    }

    private static void FirstRun(string path)
    {
        var settings = new SettingsStore(path).Load();
        Equal("Vega", settings.AssistantName);
        Equal("Clara, cercana y concisa", settings.ResponseStyle);
        Equal(ChatProvider.Magnitude, settings.Provider);
        Equal("", settings.MagnitudeModelId);
        Equal("", settings.OllamaModelId);
        Equal("", settings.ModelId);
        Equal(false, settings.SaveHistory);
        Equal(false, settings.UseMemories);
        Equal("", settings.EmbeddingModel);
        Equal(false, settings.AutoSearch);
        Equal(false, File.Exists(path));
    }

    private static void ExistingSettings(string path, string historyElement)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var xml = "<settings><assistantName>Ío</assistantName><responseStyle>Breve</responseStyle>"
            + "<provider>Ollama</provider><magnitudeModelId>Org/Model</magnitudeModelId>"
            + "<ollamaModelId>model:tag</ollamaModelId>" + historyElement + "</settings>";
        File.WriteAllText(path, xml);

        var loaded = new SettingsStore(path).Load();
        Equal(false, loaded.SaveHistory);
        AssertSaved(loaded, "Ío", "Breve", ChatProvider.Ollama, "Org/Model", "model:tag", "model:tag");
        Equal(xml, File.ReadAllText(path));
    }

    private static void SaveHistory(string path)
    {
        var store = new SettingsStore(path);
        store.Save(new ChatSettings("Ío", "Breve", ChatProvider.Ollama, "Org/Model", "model:tag", true));
        var loaded = new SettingsStore(path).Load();
        Equal(true, loaded.SaveHistory);
        AssertSaved(loaded, "Ío", "Breve", ChatProvider.Ollama, "Org/Model", "model:tag", "model:tag");

        store.Save(new ChatSettings(loaded.AssistantName, loaded.ResponseStyle, loaded.Provider,
            loaded.MagnitudeModelId, loaded.OllamaModelId, false));
        loaded = new SettingsStore(path).Load();
        Equal(false, loaded.SaveHistory);
        AssertSaved(loaded, "Ío", "Breve", ChatProvider.Ollama, "Org/Model", "model:tag", "model:tag");
    }

    private static void InvalidMemories(string path)
    {
        foreach (var element in new[] { "", "<useMemories>yes</useMemories>",
            "<useMemories><value>true</value></useMemories>" })
        {
            var xml = "<settings><provider>Ollama</provider><saveHistory>true</saveHistory>" + element + "</settings>";
            File.WriteAllText(path, xml);
            var loaded = new SettingsStore(path).Load();
            Equal(false, loaded.UseMemories);
            Equal(true, loaded.SaveHistory);
            Equal(xml, File.ReadAllText(path));
        }
    }

    private static void UseMemories(string path)
    {
        var store = new SettingsStore(path);
        store.Save(new ChatSettings("Ío", "Breve", ChatProvider.Magnitude, "local", "model:tag", false, true));
        var loaded = store.Load();
        Equal(true, loaded.UseMemories);
        Equal(false, loaded.SaveHistory);
        AssertSaved(loaded, "Ío", "Breve", ChatProvider.Magnitude, "local", "model:tag", "local");

        store.Save(new ChatSettings(loaded.AssistantName, loaded.ResponseStyle, ChatProvider.Ollama,
            loaded.MagnitudeModelId, loaded.OllamaModelId, loaded.SaveHistory, loaded.UseMemories));
        loaded = store.Load();
        Equal(true, loaded.UseMemories);
        Equal(false, loaded.SaveHistory);
        AssertSaved(loaded, "Ío", "Breve", ChatProvider.Ollama, "local", "model:tag", "model:tag");

        store.Save(new ChatSettings(loaded.AssistantName, loaded.ResponseStyle, loaded.Provider,
            loaded.MagnitudeModelId, loaded.OllamaModelId, true, false));
        loaded = store.Load();
        Equal(false, loaded.UseMemories);
        Equal(true, loaded.SaveHistory);
    }

    private static void SuggestMemories(string path)
    {
        var store = new SettingsStore(path);
        foreach (var element in new[] { "", "<suggestMemories>yes</suggestMemories>",
            "<suggestMemories><value>true</value></suggestMemories>", "<suggestMemories>true</suggestMemories>" })
        {
            bool expected = element == "<suggestMemories>true</suggestMemories>";
            var xml = "<settings><provider>Ollama</provider><saveHistory>true</saveHistory>" +
                "<useMemories>true</useMemories>" + element + "</settings>";
            File.WriteAllText(path, xml);
            var loaded = store.Load();
            Equal(xml, File.ReadAllText(path));
            Equal(true, loaded.SaveHistory);
            Equal(true, loaded.UseMemories);
            store.Save(loaded);
            var saved = File.ReadAllText(path);
            Equal(true, saved.Contains("<suggestMemories>" + (expected ? "true" : "false") + "</suggestMemories>"));
        }
    }

    private static void SemanticSearch(string path)
    {
        var store = new SettingsStore(path);
        foreach (var value in new[] { null, "yes", "<value>true</value>", "true", "false" })
        {
            var model = value == null ? "" : "nomic-embed-text:latest";
            var xml = "<settings><provider>Magnitude</provider>" + (value == null ? "" :
                "<embeddingModel>" + model + "</embeddingModel><autoSearch>" + value + "</autoSearch>") + "</settings>";
            File.WriteAllText(path, xml);
            var loaded = store.Load();
            Equal(xml, File.ReadAllText(path));
            Equal(false, loaded.SaveHistory);
            Equal(false, loaded.UseMemories);
            Equal(model, loaded.EmbeddingModel);
            Equal(value == "true", loaded.AutoSearch);
            store.Save(loaded);
            var saved = System.Xml.Linq.XElement.Load(path);
            Equal(model, (string)saved.Element("embeddingModel"));
            Equal(value == "true" ? "true" : "false", (string)saved.Element("autoSearch"));
        }
    }

    private static void LegacyEmbeddedModel(string path)
    {
        var store = new SettingsStore(path);
        foreach (var autoSearch in new[] { "", "<autoSearch>true</autoSearch>" })
        {
            var xml = "<settings><provider>Magnitude</provider><embeddingModel>" + EmbeddedModel +
                "</embeddingModel>" + autoSearch + "</settings>";
            File.WriteAllText(path, xml);
            var loaded = store.Load();
            Equal(xml, File.ReadAllText(path));
            Equal("", loaded.EmbeddingModel);
            Equal(autoSearch.Length != 0, loaded.AutoSearch);
            store.Save(loaded);
            var reopened = store.Load();
            Equal("", reopened.EmbeddingModel);
            Equal(loaded.AutoSearch, reopened.AutoSearch);
        }
    }

    private static void EmbeddedOptIn(string path)
    {
        var store = new SettingsStore(path);
        store.Save(new ChatSettings(null, null, ChatProvider.Magnitude, null, null,
            embeddingModel: EmbeddedModel));
        var reopened = new SettingsStore(path).Load();
        Equal(EmbeddedModel, reopened.EmbeddingModel);
        Equal(false, reopened.AutoSearch);
        var saved = System.Xml.Linq.XElement.Load(path);
        Equal("", (string)saved.Element("embeddingModel"));
    }

    private static void RoundTrip(string path)
    {
        const string name = "Ío & Vega";
        const string style = "Sé precisa.\r\nIncluye <ejemplos> cuando ayuden.";
        const string magnitude = "ExampleOrg/Model-GGUF";
        const string ollama = "hf.co/ExampleOrg/Model:Q4_K_M";

        var settings = new ChatSettings(name, style, ChatProvider.Ollama, magnitude, ollama);
        Equal(false, settings.SaveHistory);
        new SettingsStore(path).Save(settings);
        var loaded = new SettingsStore(path).Load();
        AssertSaved(loaded, name, style, ChatProvider.Ollama, magnitude, ollama, ollama);
        Equal(false, loaded.SaveHistory);

        new SettingsStore(path).Save(new ChatSettings(name, style, ChatProvider.Magnitude, magnitude, ollama));
        AssertSaved(new SettingsStore(path).Load(), name, style, ChatProvider.Magnitude, magnitude, ollama, magnitude);
    }

    private static void NoModel(string path)
    {
        new SettingsStore(path).Save(new ChatSettings(" ", "", ChatProvider.Ollama, "Some/Model", "  "));
        AssertSaved(new SettingsStore(path).Load(), "Vega", "Clara, cercana y concisa",
            ChatProvider.Ollama, "Some/Model", "", "");

        new SettingsStore(path).Save(new ChatSettings("Ío", "Breve", ChatProvider.Magnitude, "", "model:tag"));
        AssertSaved(new SettingsStore(path).Load(), "Ío", "Breve",
            ChatProvider.Magnitude, "", "model:tag", "");
    }

    private static void SystemPrompt()
    {
        var settings = new ChatSettings("Ío", "Usa ejemplos cuando sean útiles.", ChatProvider.Ollama, "", "model:tag");
        Equal("Eres Ío.\nEstilo de respuesta: Usa ejemplos cuando sean útiles.", settings.SystemPrompt);
    }

    private static void AssertSaved(ChatSettings actual, string name, string style, ChatProvider provider,
        string magnitude, string ollama, string active)
    {
        Equal(name, actual.AssistantName);
        Equal(style, actual.ResponseStyle);
        Equal(provider, actual.Provider);
        Equal(magnitude, actual.MagnitudeModelId);
        Equal(ollama, actual.OllamaModelId);
        Equal(active, actual.ModelId);
    }

    private static int Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine("PASS: " + name);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAIL: {0}: {1}", name, error.Message);
            return 1;
        }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!object.Equals(expected, actual))
            throw new InvalidOperationException(string.Format("Expected [{0}], got [{1}].", expected, actual));
    }
}
