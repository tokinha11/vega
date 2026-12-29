using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Vega;

internal static class SemanticTests
{
    private static int Main(string[] args)
    {
        int failed = Run("manual ranks both sources across every page", () => Rank(args[0], false))
            + Run("automatic ranks all memories and only the latest 16 turns", () => Rank(args[0], true))
            + Run("cancellation discards the in-flight scores and stops scanning", () => Cancel(args[0]))
            + Run("empty sources create nothing; low scores do not become results", () => Empty(args[0]))
            + Run("reserved model never contacts Ollama when unavailable", () => EmbeddedUnavailable(args[0]))
            + Run("registered local search handles both modes without replacing Ollama", () => EmbeddedDispatch(args[0]));
        failed += Run("manual and automatic search only score the selected answer after replacement", () => Replacement(args[0]));
        Console.WriteLine("{0} passed, {1} failed", 7 - failed, failed);
        return failed == 0 ? 0 : 1;
    }

    private static void Rank(string root, bool automatic)
    {
        string directory = Path.Combine(root, automatic ? "auto" : "manual");
        var memories = new MemoryStore(Path.Combine(directory, "memories.db"));
        var history = new HistoryStore(Path.Combine(directory, "history.db"));
        for (int i = 0; i < 32; i++) memories.Add("recuerdo " + i);
        Guid thread = history.CreateThread(ChatProvider.Ollama, "chat", "antiguo", "respuesta");
        for (int i = 1; i < 34; i++)
            history.AppendTurn(thread, "pregunta " + i, "respuesta");
        string limit = new string('a', 498) + "😀";
        string excerpt = new string('b', 250) + "\n" + new string('c', 249);
        history.AppendTurn(thread, new string('b', 600), new string('c', 600));
        // Make the last row of the first page unreadable without removing its cursor.
        using (var db = new HistoryDatabase(Path.Combine(directory, "history.db"), HistoryDatabase.Access.ReadWrite))
            db.Execute("UPDATE turns SET answer = X'00' WHERE id = 20");

        var seen = new List<string>();
        var scores = new Dictionary<string, double> {
            { "antiguo\nrespuesta", .99 }, { "recuerdo 31", .95 }, { excerpt, .90 },
            { "pregunta 33\nrespuesta", .8 }, { "recuerdo 0", .5 }, { "recuerdo 1", .49 }, { "recuerdo 2", .5 }
        };
        var chat = new LocalChat { Score = (model, query, texts, token) => {
            Equal("embedding", model);
            Equal(limit, query);
            Equal(CancellationToken.None, token);
            Equal(true, texts.Length > 0 && texts.Length <= 16 && texts.All(text => text.Length <= 500));
            seen.AddRange(texts);
            return texts.Select(text => scores.ContainsKey(text) ? scores[text] : 0).ToArray();
        } };
        try
        {
            SemanticSearch.FindAsync(chat, memories, history, "embedding", limit + "x", automatic,
                CancellationToken.None).GetAwaiter().GetResult();
            throw new Exception("A partial query was scored");
        }
        catch (InvalidOperationException error) { Equal("La consulta de búsqueda supera las 500 unidades UTF-16.", error.Message); }
        Equal(0, seen.Count);
        string[] results = SemanticSearch.FindAsync(chat, memories, history, "embedding", limit,
            automatic, CancellationToken.None).GetAwaiter().GetResult();
        var expected = new List<string> {
            "Recuerdo: recuerdo 31", "Historial: " + excerpt, "Historial: pregunta 33\nrespuesta"
        };
        if (!automatic)
        {
            expected.Insert(0, "Historial: antiguo\nrespuesta");
            expected.Add("Recuerdo: recuerdo 0");
        }
        Equal(string.Join("\n", expected), string.Join("\n", results));
        var turns = Enumerable.Range(automatic ? 19 : 1, automatic ? 15 : 33)
            .Where(i => i != 19).Reverse().Select(i => "pregunta " + i + "\nrespuesta");
        var passages = Enumerable.Range(0, 32).Select(i => "recuerdo " + i).Concat(new[] { excerpt }).Concat(turns);
        if (!automatic) passages = passages.Concat(new[] { "antiguo\nrespuesta" });
        Equal(true, seen.SequenceEqual(passages));
        Equal(true, history.ListThreads().Single().Id == thread);
        Equal(32, history.ReadSearchPage(null, 32).Length);
        Equal(3, history.ReadSearchPage(4, 16).Length);
        Equal(32, memories.List().Length);
    }

    private static void Cancel(string root)
    {
        var memories = new MemoryStore(Path.Combine(root, "cancel-memories.db"));
        var history = new HistoryStore(Path.Combine(root, "cancel-history.db"));
        for (int i = 0; i < 17; i++) memories.Add("recuerdo " + i);
        using (var cancellation = new CancellationTokenSource())
        {
            int calls = 0;
            var chat = new LocalChat { Score = (model, query, texts, token) => {
                Equal(cancellation.Token, token);
                calls++;
                cancellation.Cancel();
                return new double[texts.Length];
            } };
            var search = SemanticSearch.FindAsync(chat, memories, history, "embedding", "consulta", false, cancellation.Token);
            try { search.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { Equal(true, search.IsCanceled); }
            Equal(true, search.IsCanceled);
            Equal(1, calls);
            Equal(17, memories.List().Length);
        }
    }

    private static void Empty(string root)
    {
        string directory = Path.Combine(root, "absent");
        var memories = new MemoryStore(Path.Combine(directory, "memories.db"));
        var history = new HistoryStore(Path.Combine(directory, "history.db"));
        Equal(0, SemanticSearch.FindAsync(new LocalChat(), memories, history, "embedding", "consulta",
            false, CancellationToken.None).GetAwaiter().GetResult().Length);
        Equal(false, Directory.Exists(directory));
        memories.Add("recuerdo");
        var chat = new LocalChat { Score = (model, query, texts, token) => new[] { .49 } };
        Equal(0, SemanticSearch.FindAsync(chat, memories, history, "embedding", "consulta", false,
            CancellationToken.None).GetAwaiter().GetResult().Length);
        Equal("recuerdo", memories.List().Single().Text);
    }

    private static void EmbeddedUnavailable(string root)
    {
        var memories = new MemoryStore(Path.Combine(root, "reserved", "memories.db"));
        var history = new HistoryStore(Path.Combine(root, "reserved", "history.db"));
        memories.Add("recuerdo sintético");
        var thread = history.CreateThread(ChatProvider.Magnitude, "chat", "pregunta", "respuesta");
        int ollamaCalls = 0;
        var chat = new LocalChat { Score = (m, q, texts, c) => { ollamaCalls++; return new[] { .9, .8 }; } };
        foreach (bool automatic in new[] { false, true })
        {
            string message = null;
            try
            {
                SemanticSearch.FindAsync(chat, memories, history, "vega://embeddinggemma", "consulta", automatic,
                    CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (InvalidOperationException error) { message = error.Message; }
            Equal(0, ollamaCalls);
            Equal("EmbeddingGemma local no está disponible. Revisa su instalación y la configuración de Vega.", message);
        }
        Equal("recuerdo sintético", memories.List().Single().Text);
        Equal(thread, history.ListThreads().Single().Id);
    }

    private static void EmbeddedDispatch(string root)
    {
        var memories = new MemoryStore(Path.Combine(root, "dispatch", "memories.db"));
        var history = new HistoryStore(Path.Combine(root, "dispatch", "history.db"));
        memories.Add("recuerdo sintético");
        int ollamaCalls = 0, embeddedCalls = 0;
        using (var cancellation = new CancellationTokenSource())
        {
            var chat = new LocalChat { Score = (model, query, texts, token) => {
                Equal("ollama:installed", model);
                ollamaCalls++;
                return new[] { .9 };
            } };
            SemanticSearch.EmbeddedLookup = (query, automatic, token) => {
                Equal("consulta", query);
                Equal(cancellation.Token, token);
                embeddedCalls++;
                return Task.FromResult(new[] { automatic ? "automática" : "manual" });
            };
            try
            {
                foreach (bool automatic in new[] { false, true })
                    Equal(automatic ? "automática" : "manual", SemanticSearch.FindAsync(chat, memories, history,
                        "vega://embeddinggemma", " consulta ", automatic, cancellation.Token).GetAwaiter().GetResult().Single());
                Equal(2, embeddedCalls);
                Equal(0, ollamaCalls);
                Equal("Recuerdo: recuerdo sintético", SemanticSearch.FindAsync(chat, memories, history,
                    "ollama:installed", "consulta", false, cancellation.Token).GetAwaiter().GetResult().Single());
                Equal(2, embeddedCalls);
                Equal(1, ollamaCalls);
            }
            finally { SemanticSearch.EmbeddedLookup = null; }
        }
        Equal("recuerdo sintético", memories.List().Single().Text);
    }

    private static void Replacement(string root)
    {
        var memories = new MemoryStore(Path.Combine(root, "replace", "memories.db"));
        var history = new HistoryStore(Path.Combine(root, "replace", "history.db"));
        Guid thread = history.CreateThread(ChatProvider.Magnitude, "chat", "pregunta", "anterior");
        long turn = history.ReadSearchPage(null, 1).Single().Id;
        string expected = "pregunta\nanterior";
        var chat = new LocalChat { Score = (m, q, texts, c) => {
            Equal(expected, texts.Single());
            return new[] { .9 };
        } };
        Action<bool> search = automatic =>
            Equal("Historial: " + expected, SemanticSearch.FindAsync(chat, memories, history, "embedding",
                "consulta", automatic, CancellationToken.None).GetAwaiter().GetResult().Single());
        search(false);
        search(true);
        Equal(true, history.TryReplaceLastAnswer(thread, turn, "pregunta", "anterior", "elegida"));
        expected = "pregunta\nelegida";
        search(false);
        search(true);
    }

    private static int Run(string name, Action test)
    {
        try { test(); Console.WriteLine("PASS " + name); return 0; }
        catch (Exception error) { Console.Error.WriteLine("FAIL " + name + ": " + error.Message); return 1; }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception(string.Format("Expected [{0}], got [{1}]", expected, actual));
    }
}

namespace Vega
{
    internal sealed class LocalChat
    {
        internal Func<string, string, string[], CancellationToken, double[]> Score;

        public Task<double[]> ScoreAsync(string model, string query, string[] texts, CancellationToken token)
        {
            return Task.FromResult(Score(model, query, texts, token));
        }
    }
}
