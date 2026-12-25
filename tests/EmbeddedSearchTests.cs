using System;
using System.Threading;

#if FAKE_GEMMA
namespace Vega
{
    public sealed class GemmaEncoder : IDisposable
    {
        public GemmaEncoder() { ((Action)AppDomain.CurrentDomain.GetData("load"))(); }
        public float[] Encode(string text, bool query, CancellationToken token)
        {
            return ((Func<string, bool, CancellationToken, float[]>)AppDomain.CurrentDomain.GetData("encode"))(text, query, token);
        }
        public void Dispose() { ((Action)AppDomain.CurrentDomain.GetData("dispose"))(); }
    }
}
#else
internal static class EmbeddedSearchTests
{
    private const string Warming = "La búsqueda semántica integrada aún se está preparando.";
    private const string Unavailable = "No se pudo iniciar la búsqueda semántica integrada. Ejecuta setup-embeddings.cmd.";
    private const string IndexBusy = "La base de datos de búsqueda semántica integrada está ocupada. Inténtalo de nuevo.";
    private const string IndexError = "No se pudo actualizar el índice de búsqueda semántica integrada.";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
    private static int passed;

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2) Missing(args[0]);
            else
            {
                Rank(args[0]);
                Mutations(args[0]);
                Excerpt(args[0]);
                Cancellation(args[0]);
                Stale(args[0]);
                Disposal(args[0]);
                CommitCancellation(args[0]);
                Contention(args[0]);
                LookupAfterContention(args[0]);
                BackfillContention(args[0]);
                ModelFailureIsNotContention(args[0]);
            }
            Console.WriteLine("Passed: " + passed);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static void Missing(string root)
    {
        var f = new Fixture(root, "missing");
        using (var search = f.Open())
        {
            WaitFor(() => Error(search) == Unavailable);
            Require(f.Loads == 0 && f.Documents == 0 && f.Queries == 0, "Loaded fallback encoder from working directory");
        }
        Pass("missing encoder does not fall back, even with a DLL in the working directory");
    }

    private static void Rank(string root)
    {
        var f = new Fixture(root, "rank");
        f.Memories.Add("medio memoria");
        f.Memories.Add("bajo umbral");
        f.Memories.Add("alto memoria");
        var thread = f.History.CreateThread(Vega.ChatProvider.Magnitude, "modelo", "alto antiguo", "respuesta");
        for (int i = 0; i < 33; i++) f.History.AppendTurn(thread, i < 30 ? "bajo turno" : "medio turno " + i, "respuesta");
        using (var search = f.Open())
        {
            Expect(Ready(search), "Recuerdo: alto memoria", "Historial: alto antiguo\nrespuesta", "Recuerdo: medio memoria",
                "Historial: medio turno 32\nrespuesta", "Historial: medio turno 31\nrespuesta");
            int queries = f.Queries;
            Expect(Find(search, true), "Recuerdo: alto memoria", "Recuerdo: medio memoria", "Historial: medio turno 32\nrespuesta");
            Require(f.Documents == 37 && f.Queries == queries + 1, "Search did not encode only the query");
            Expect(search.FindAsync("  ", false, CancellationToken.None).GetAwaiter().GetResult());
            try
            {
                search.FindAsync(new string('x', 501), false, CancellationToken.None).GetAwaiter().GetResult();
                throw new Exception("Oversize query was accepted");
            }
            catch (InvalidOperationException e) { Require(e.Message == "La consulta de búsqueda supera las 500 unidades UTF-16.", e.Message); }
            Require(f.Documents == 37 && f.Queries == queries + 1, "Invalid query encoded text");
        }
        f.WaitDisposed();
        using (var search = f.Open()) { Require(Ready(search).Length == 5 && f.Documents == 37, "Reopen re-encoded existing documents"); }
        f.WaitDisposed();
        Pass("persistent backfill, query-only cosine/floor, labels and both result windows");
    }

    private static void Mutations(string root)
    {
        var f = new Fixture(root, "mutations");
        using (var search = f.Open())
        {
            Expect(Ready(search));
            // Host windows create their own store instances for the same database.
            var writer = new Vega.MemoryStore(f.Memories.DatabasePath);
            var historyWriter = new Vega.HistoryStore(f.History.DatabasePath);
            Guid id = writer.Add("alto inicial");
            WaitFor(() => Has(search, "Recuerdo: alto inicial"));
            Require(f.Memories.Edit(id, "medio modificado"), "Edit did not commit");
            WaitFor(() => Has(search, "Recuerdo: medio modificado"));
            Guid thread = historyWriter.CreateThread(Vega.ChatProvider.Magnitude, "modelo", "alto primero", "respuesta");
            WaitFor(() => Has(search, "Historial: alto primero\nrespuesta"));
            Require(historyWriter.AppendTurn(thread, "medio segundo", "respuesta"), "Append did not commit");
            WaitFor(() => Has(search, "Historial: medio segundo\nrespuesta"));
            Require(!f.Memories.Edit(Guid.NewGuid(), "alto inexistente") &&
                !f.History.AppendTurn(Guid.NewGuid(), "alto inexistente", "respuesta"), "Rejected write succeeded");
            Expect(Find(search), "Historial: alto primero\nrespuesta", "Recuerdo: medio modificado", "Historial: medio segundo\nrespuesta");
            Require(f.Memories.Delete(id) && f.History.DeleteThread(thread), "Delete did not commit");
            Expect(Find(search));
            Require(f.Documents == 4, "Existing or rejected documents were encoded");
        }
        f.WaitDisposed();
        Pass("post-commit add/edit/create/append only; deletes vanish without inference");
    }

    private static void Excerpt(string root)
    {
        var f = new Fixture(root, "excerpt");
        string question = "alto " + new string('q', 244) + "😀" + new string('q', 3000);
        string answer = new string('a', 3000);
        var thread = f.History.CreateThread(Vega.ChatProvider.Magnitude, "modelo", question, answer);
        string expected = question.Substring(0, 249) + "\n" + answer.Substring(0, 250);
        f.BeforeEncode = (text, query, token) => { if (!query) Require(text == expected, "Encoder input differs from bounded history excerpt"); };
        using (var search = f.Open())
        {
            Expect(Ready(search), "Historial: " + expected);
            Require(f.Documents == 1 && f.History.ReadThread(thread).Turns[0].Item1 == question, "History text was rewritten");
        }
        f.WaitDisposed();
        Pass("very long turns reuse the 500 UTF-16 balanced, surrogate-safe excerpt");
    }

    private static void Cancellation(string root)
    {
        var f = new Fixture(root, "cancel");
        using (var entered = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        using (var cancel = new CancellationTokenSource())
        using (var search = f.Open())
        {
            Ready(search);
            int caller = Thread.CurrentThread.ManagedThreadId;
            f.BeforeEncode = (text, query, token) => {
                Require(Thread.CurrentThread.ManagedThreadId != caller, "Inference ran on caller thread");
                if (text == "cancelar") { entered.Set(); Wait(release); }
            };
            var task = search.FindAsync("cancelar", false, cancel.Token);
            try { Wait(entered); cancel.Cancel(); }
            finally { release.Set(); }
            try { task.GetAwaiter().GetResult(); throw new Exception("Cancelled query produced a result"); }
            catch (OperationCanceledException e) { Require(e.CancellationToken == cancel.Token, "Lost the caller's cancellation token"); }
            entered.Reset();
            release.Reset();
            var disabled = search.FindAsync("cancelar", false, CancellationToken.None);
            try
            {
                Wait(entered);
                search.Dispose();
            }
            finally { release.Set(); }
            try { disabled.GetAwaiter().GetResult(); throw new Exception("Disabled search produced a result"); }
            catch (InvalidOperationException e) { Require(e.Message == "La búsqueda semántica integrada está desactivada.", e.Message); }
        }
        f.WaitDisposed();
        Pass("query inference off caller thread; cancellation and disable during inference");
    }

    private static void Stale(string root)
    {
        var f = new Fixture(root, "stale");
        using (var entered = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        using (var search = f.Open())
        {
            Ready(search);
            f.BeforeEncode = (text, query, token) => {
                if (text.StartsWith("alto obsoleto", StringComparison.Ordinal)) { entered.Set(); Wait(release); }
            };
            var old = f.History.CreateThread(Vega.ChatProvider.Magnitude, "modelo", "alto obsoleto", "respuesta");
            try
            {
                Wait(entered);
                Require(f.History.DeleteThread(old), "Delete blocked during inference");
                f.History.CreateThread(Vega.ChatProvider.Magnitude, "modelo", "bajo reemplazo", "respuesta");
            }
            finally { release.Set(); }
            WaitFor(() => f.Documents == 2);
            Expect(Find(search));
        }
        f.WaitDisposed();
        Pass("deleted/reused history ID does not inherit the obsolete vector");
    }

    private static void Disposal(string root)
    {
        var f = new Fixture(root, "dispose");
        using (var entered = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        {
            f.Memories.Add("alto pendiente");
            f.BeforeEncode = (text, query, token) => { if (!query) { entered.Set(); Wait(release); } };
            using (var search = f.Open())
            {
                try
                {
                    Wait(entered);
                    Require(Error(search) == Warming, "Search before readiness did not fail promptly");
                    // The encoder deliberately ignores cancellation until released.
                    Require(System.Threading.Tasks.Task.Run(() => search.Dispose()).Wait(TimeSpan.FromSeconds(1)),
                        "Dispose waited for inference");
                }
                finally { release.Set(); }
            }
        }
        f.WaitDisposed();
        f.BeforeEncode = null;
        using (var search = f.Open())
        {
            Expect(Ready(search), "Recuerdo: alto pendiente");
            Require(f.Documents == 2, "Disposed service persisted its unfinished result");
        }
        f.WaitDisposed();
        Pass("unready is explicit; disposal neither waits for nor persists unfinished inference");
    }

    private static void CommitCancellation(string root)
    {
        var f = new Fixture(root, "commit");
        Guid id = f.Memories.Add("alto pendiente");
        var index = new Vega.VectorIndex(f.Memories.DatabasePath, f.History.DatabasePath, "synthetic");
        int checks = 0;
        try
        {
            index.FillMemory(id, text => {
                var vector = new float[768];
                vector[0] = 1;
                return vector;
            }, () => { if (++checks == 2) throw new OperationCanceledException(); });
            throw new Exception("Index did not check cancellation before commit");
        }
        catch (OperationCanceledException) { }
        Require(index.ReadMemory(id) == null && f.Memories.List()[0].Text == "alto pendiente",
            "Cancelled commit persisted a vector or changed its source");
        Pass("cancellation at commit rolls back the vector without changing its source");
    }

    private static void Contention(string root)
    {
        var f = new Fixture(root, "contention");
        f.Memories.Add("alto guardado");
        using (var entered = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        using (var search = f.Open())
        {
            Expect(Ready(search), "Recuerdo: alto guardado");
            int attempts = 0;
            f.BeforeEncode = (text, query, token) => {
                if (!query && text == "medio pendiente" && Interlocked.Increment(ref attempts) == 1)
                {
                    entered.Set();
                    Wait(release);
                }
            };
            f.Memories.Add("medio pendiente");
            try
            {
                Wait(entered);
                using (var writer = HoldWriter(f))
                {
                    release.Set();
                    WaitFor(() => {
                        if (Volatile.Read(ref attempts) > 1) return true;
                        Expect(Find(search), "Recuerdo: alto guardado");
                        return false;
                    });
                    writer.Execute("ROLLBACK");
                }
            }
            finally { release.Set(); }
            WaitFor(() => Has(search, "Recuerdo: medio pendiente"));
            f.Memories.Add("alto posterior");
            WaitFor(() => Has(search, "Recuerdo: alto posterior"));
            Expect(Find(search), "Recuerdo: alto guardado", "Recuerdo: alto posterior", "Recuerdo: medio pendiente");
            Require(f.Documents == Volatile.Read(ref attempts) + 2 && f.Loads == 1, "Contention re-encoded committed work or reloaded the encoder");
        }
        f.WaitDisposed();
        Pass("transient SQLite write contention preserves saved results and queued changes");
    }

    private static void LookupAfterContention(string root)
    {
        var f = new Fixture(root, "lookup-after-contention");
        int attempts = 0;
        using (var entered = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        using (var recover = new ManualResetEventSlim())
        using (var search = f.Open())
        {
            Expect(Ready(search));
            f.BeforeEncode = (text, query, token) => {
                if (query) return;
                int attempt = Interlocked.Increment(ref attempts);
                if (attempt == 1) { entered.Set(); Wait(release); }
                if (attempt == 5) Wait(recover);
            };
            f.Memories.Add("alto pendiente");
            try
            {
                Wait(entered);
                using (var writer = HoldWriter(f))
                {
                    release.Set();
                    WaitFor(() => Volatile.Read(ref attempts) == 4);
                    Thread.Sleep(200); // Let the last SQLite attempt fail with the lock still held.
                    Require(Volatile.Read(ref attempts) == 4, "Contention exceeded its retry budget");
                    writer.Execute("ROLLBACK");
                }
                var first = search.FindAsync("consulta", false, CancellationToken.None);
                WaitFor(() => Volatile.Read(ref attempts) == 5); // The pending ID is now in flight.
                var concurrent = search.FindAsync("consulta", true, CancellationToken.None);
                foreach (var lookup in new[] { first, concurrent })
                {
                    Require(SpinWait.SpinUntil(() => lookup.IsCompleted, TimeSpan.FromSeconds(2)), "Lookup did not report busy during recovery");
                    try { lookup.GetAwaiter().GetResult(); throw new Exception("Lookup succeeded with the saved record still unindexed"); }
                    catch (InvalidOperationException error) { Require(error.Message == IndexBusy, error.Message); }
                }
            }
            finally { release.Set(); recover.Set(); }
            WaitFor(() => {
                try { Expect(Find(search), "Recuerdo: alto pendiente"); return true; }
                catch (InvalidOperationException error) { if (error.Message != IndexBusy) throw; return false; }
            });
        }
        f.WaitDisposed();
        Pass("lookups after an exhausted retry budget report busy until the saved match is searchable");
    }

    private static void BackfillContention(string root)
    {
        var f = new Fixture(root, "busy-backfill");
        f.Memories.Add("alto ya indexado");
        f.Memories.Add("medio backfill");
        int committed = 0, pending = 0;
        using (var entered = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        {
            f.BeforeEncode = (text, query, token) => {
                if (query) return;
                if (text == "alto ya indexado") Interlocked.Increment(ref committed);
                else if (Interlocked.Increment(ref pending) == 1) { entered.Set(); Wait(release); }
            };
            using (var search = f.Open())
            {
                try
                {
                    Wait(entered);
                    using (var writer = HoldWriter(f))
                    {
                        release.Set();
                        WaitFor(() => {
                            string error = Error(search);
                            if (error == Warming) return false;
                            Require(error == IndexBusy, "Persistent lock did not pause backfill: " + error);
                            return true;
                        });
                        int attempts = Volatile.Read(ref pending);
                        Require(attempts >= 4 && attempts <= 5 && f.Queries == 0, "Backfill did not pause after bounded retries");
                        writer.Execute("ROLLBACK");
                    }
                }
                finally { release.Set(); }
                Expect(Ready(search), "Recuerdo: alto ya indexado", "Recuerdo: medio backfill");
                Require(committed == 1 && f.Loads == 1, "Backfill repeated committed inference or reloaded the encoder");
            }
        }
        f.WaitDisposed();
        Pass("persistent lock pauses startup; a later lookup resumes pending backfill without re-encoding committed work");
    }

    private static void ModelFailureIsNotContention(string root)
    {
        var f = new Fixture(root, "model-failure");
        f.Memories.Add("alto inválido");
        f.BeforeEncode = (text, query, token) => { throw new System.IO.IOException("No se pudo acceder al historial de Vega (SQLite 5)."); };
        using (var search = f.Open())
        {
            WaitFor(() => Error(search) == IndexError);
            f.Memories.Add("medio posterior");
            Require(Error(search) == IndexError && f.Documents == 1 && f.Queries == 0, "Retried a model error based on its text");
        }
        f.WaitDisposed();
        Pass("a model error is not retried even if its message resembles SQLite");
    }

    private static Vega.HistoryDatabase HoldWriter(Fixture f)
    {
        var writer = new Vega.HistoryDatabase(f.Memories.DatabasePath, Vega.HistoryDatabase.Access.ReadWrite);
        try { writer.Execute("BEGIN IMMEDIATE"); return writer; }
        catch { writer.Dispose(); throw; }
    }

    private sealed class Fixture
    {
        internal readonly Vega.MemoryStore Memories;
        internal readonly Vega.HistoryStore History;
        private readonly AutoResetEvent disposed = new AutoResetEvent(false);
        internal Action<string, bool, CancellationToken> BeforeEncode;
        internal int Loads, Documents, Queries;
        internal Fixture(string root, string name)
        {
            string directory = System.IO.Path.Combine(root, name);
            Memories = new Vega.MemoryStore(System.IO.Path.Combine(directory, "memories.sqlite3"));
            History = new Vega.HistoryStore(System.IO.Path.Combine(directory, "history.sqlite3"));
        }
        internal Vega.EmbeddedSearch Open()
        {
            var domain = AppDomain.CurrentDomain;
            domain.SetData("load", (Action)(() => Interlocked.Increment(ref Loads)));
            domain.SetData("dispose", (Action)(() => disposed.Set()));
            domain.SetData("encode", (Func<string, bool, CancellationToken, float[]>)Encode);
            return new Vega.EmbeddedSearch(Memories, History);
        }
        internal void WaitDisposed() { Require(disposed.WaitOne(Deadline), "Encoder was not disposed"); }
        private float[] Encode(string text, bool query, CancellationToken token)
        {
            if (query) Interlocked.Increment(ref Queries); else Interlocked.Increment(ref Documents);
            var before = BeforeEncode;
            if (before != null) before(text, query, token);
            var vector = new float[768];
            vector[0] = query || text.StartsWith("alto", StringComparison.Ordinal) ? 1f :
                text.StartsWith("medio", StringComparison.Ordinal) ? 0.31f : 0.29f;
            vector[1] = (float)Math.Sqrt(1 - vector[0] * vector[0]);
            return vector;
        }
    }

    private static string[] Find(Vega.EmbeddedSearch search, bool automatic = false)
    {
        return search.FindAsync("consulta", automatic, CancellationToken.None).GetAwaiter().GetResult();
    }
    private static string Error(Vega.EmbeddedSearch search)
    {
        try { Find(search); return null; }
        catch (InvalidOperationException error) { return error.Message; }
    }
    private static string[] Ready(Vega.EmbeddedSearch search)
    {
        string[] results = null;
        WaitFor(() => {
            try { results = Find(search); return true; }
            catch (InvalidOperationException e) { if (e.Message != Warming) throw; return false; }
        });
        return results;
    }
    private static bool Has(Vega.EmbeddedSearch search, string text) { return Array.IndexOf(Find(search), text) >= 0; }
    private static void Expect(string[] actual, params string[] expected)
    {
        Require(actual.Length == expected.Length, "Unexpected results: " + string.Join(" | ", actual));
        for (int i = 0; i < actual.Length; i++) Require(actual[i] == expected[i], "Unexpected result: " + actual[i]);
    }
    private static void WaitFor(Func<bool> predicate) { Require(SpinWait.SpinUntil(predicate, Deadline), "Timed out waiting for expected result"); }
    private static void Wait(ManualResetEventSlim gate) { Require(gate.Wait(Deadline), "Timed out waiting for inference gate"); }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Pass(string name) { passed++; Console.WriteLine("PASS: " + name); }
}
#endif
