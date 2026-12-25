using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace Vega
{
    internal sealed class EmbeddedSearch : IDisposable
    {
        // setup.ps1 pins the quantized model and tokenizer at this revision. Change this key if
        // either prompt, the 2048-token/EOS policy, or the document excerpt policy changes.
        private const string EncoderRevision = "5090578d9565bb06545b4552f76e6bc2c93e4a66/quantized/eos2048/" +
            "task: search result | query: /title: none | text: /memory-exact/history-balanced500-v1";
        private const string Warming = "La búsqueda semántica integrada aún se está preparando.";
        private const string Unavailable = "No se pudo iniciar la búsqueda semántica integrada. Ejecuta setup-embeddings.cmd.";
        private const string IndexError = "No se pudo actualizar el índice de búsqueda semántica integrada.";
        private const string IndexBusy = "La base de datos de búsqueda semántica integrada está ocupada. Inténtalo de nuevo.";
        private const string Disabled = "La búsqueda semántica integrada está desactivada.";
        private const double RelevanceFloor = 0.30;
        private const int PageSize = 32;
        private const int AutomaticTurns = 16;
        private static readonly int[] ContentionDelays = { 25, 50, 100 }; // ms between background attempts
        private readonly MemoryStore memories;
        private readonly HistoryStore history;
        private readonly VectorIndex index;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        // Keep this service's SQLite reads and writes from colliding. No connection is open
        // during inference, and callers never take this gate on the UI thread.
        private readonly SemaphoreSlim operation = new SemaphoreSlim(1);
        private readonly object queueGate = new object();
        private readonly HashSet<Guid> queuedMemories = new HashSet<Guid>();
        private readonly HashSet<long> queuedTurns = new HashSet<long>();
        private IDisposable encoder;
        private Func<string, bool, CancellationToken, float[]> encode;
        private bool draining;
        private bool recovering;
        private bool savedDuringPass;
        private volatile bool ready;
        private volatile InvalidOperationException failure;
        private int disposed;

        internal EmbeddedSearch(MemoryStore memories, HistoryStore history)
        {
            this.memories = memories;
            this.history = history;
            index = new VectorIndex(memories.DatabasePath, history.DatabasePath, EncoderRevision);
            lock (queueGate)
            {
                MemoryStore.MemorySaved += OnMemorySaved;
                HistoryStore.TurnSaved += OnTurnSaved;
                StartDrain();
            }
        }

        internal Task<string[]> FindAsync(string query, bool automatic, CancellationToken token)
        {
            return Task.Run(async () => {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(query)) return new string[0];
                string prompt = query.Trim();
                if (prompt.Length > MemoryStore.MaxTextLength)
                    throw new InvalidOperationException("La consulta de búsqueda supera las 500 unidades UTF-16.");
                if (Volatile.Read(ref disposed) != 0)
                    throw new InvalidOperationException(Disabled);
                lock (queueGate)
                {
                    var error = failure;
                    if (error != null) throw error;
                    bool paused = !draining;
                    if (!ready || queuedMemories.Count != 0 || queuedTurns.Count != 0) StartDrain();
                    if (!ready) throw new InvalidOperationException(paused ? IndexBusy : Warming);
                    if (recovering) throw new InvalidOperationException(IndexBusy);
                }
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token))
                {
                    try
                    {
                        await operation.WaitAsync(linked.Token).ConfigureAwait(false);
                        try
                        {
                            var results = Rank(Encode(prompt, true, linked.Token), automatic, linked.Token);
                            lock (queueGate)
                            {
                                CheckActive(linked.Token);
                                if (recovering) throw new InvalidOperationException(IndexBusy);
                                return results;
                            }
                        }
                        finally { operation.Release(); }
                    }
                    catch (HistoryDatabase.ContentionException error) { throw new InvalidOperationException(IndexBusy, error); }
                    catch (OperationCanceledException)
                    {
                        token.ThrowIfCancellationRequested();
                        if (Volatile.Read(ref disposed) != 0) throw new InvalidOperationException(Disabled);
                        throw;
                    }
                }
            }, token);
        }

        private string[] Rank(float[] query, bool automatic, CancellationToken token)
        {
            double squared = 0;
            if (query != null && query.Length == 768)
                foreach (double value in query) squared += value * value;
            if (!(squared > 0) || double.IsInfinity(squared))
                throw new InvalidOperationException("El codificador devolvió un vector de consulta no válido.");
            double length = Math.Sqrt(squared);
            int limit = automatic ? 3 : 5;
            var best = new List<Tuple<double, string>>(limit);
            CheckActive(token);
            foreach (var memory in memories.List())
            {
                CheckActive(token);
                string text;
                var vector = index.ReadMemory(memory.Id, out text);
                Consider(best, limit, query, length, vector, "Recuerdo: ", text);
            }
            foreach (long id in TurnIds(automatic, token))
            {
                CheckActive(token);
                string text;
                var vector = index.ReadTurn(id, out text);
                Consider(best, limit, query, length, vector, "Historial: ", text);
            }
            CheckActive(token);
            return best.Select(result => result.Item2).ToArray();
        }

        private static void Consider(List<Tuple<double, string>> best, int limit, float[] query,
            double queryLength, float[] vector, string label, string text)
        {
            if (vector == null || string.IsNullOrWhiteSpace(text)) return;
            double dot = 0, squared = 0;
            for (int i = 0; i < vector.Length; i++)
            {
                dot += (double)query[i] * vector[i];
                squared += (double)vector[i] * vector[i];
            }
            double score = dot / (queryLength * Math.Sqrt(squared));
            if (score < RelevanceFloor) return;
            // Equal scores keep source order, with newest first for history.
            int position = best.FindIndex(result => score > result.Item1);
            if (position < 0) position = best.Count;
            if (position >= limit) return;
            if (best.Count == limit) best.RemoveAt(limit - 1);
            best.Insert(position, Tuple.Create(score, label + text));
        }

        private IEnumerable<long> TurnIds(bool automatic, CancellationToken token)
        {
            long? before = null;
            while (true)
            {
                CheckActive(token);
                var page = history.ReadSearchPage(before, automatic ? AutomaticTurns : PageSize);
                foreach (var turn in page) yield return turn.Id;
                if (automatic || page.Length < PageSize) yield break;
                before = page[page.Length - 1].Id;
            }
        }

        private void OnMemorySaved(string path, Guid id)
        {
            if (!string.Equals(path, memories.DatabasePath, StringComparison.OrdinalIgnoreCase)) return;
            lock (queueGate)
            {
                if (Volatile.Read(ref disposed) != 0 || failure != null) return;
                queuedMemories.Add(id);
                savedDuringPass = true;
                StartDrain();
            }
        }

        private void OnTurnSaved(string path, long id)
        {
            if (!string.Equals(path, history.DatabasePath, StringComparison.OrdinalIgnoreCase)) return;
            lock (queueGate)
            {
                if (Volatile.Read(ref disposed) != 0 || failure != null) return;
                queuedTurns.Add(id);
                savedDuringPass = true;
                StartDrain();
            }
        }

        // Called with queueGate; no SQLite or inference work takes that lock.
        private void StartDrain()
        {
            if (draining) return;
            draining = true;
            Task.Run((Func<Task>)DrainAsync);
        }

        private async Task DrainAsync()
        {
            var token = lifetime.Token;
            try
            {
                if (encoder == null) LoadEncoder(token);
                int retries = 0;
                while (true)
                {
                    lock (queueGate) savedDuringPass = false;
                    try
                    {
                        if (!ready)
                        {
                            CheckActive(token);
                            // On a restarted backfill Fill skips vectors that already committed.
                            foreach (var memory in memories.List()) FillMemory(memory.Id, token);
                            foreach (long id in TurnIds(false, token)) FillTurn(id, token);
                            ready = true;
                            retries = 0;
                        }
                        DrainSaves(token, ref retries);
                        return;
                    }
                    catch (HistoryDatabase.ContentionException)
                    {
                        lock (queueGate)
                        {
                            if (retries == ContentionDelays.Length)
                            {
                                if (ready) recovering = true;
                                // Park until a save or lookup asks for another pass. Don't lose a save
                                // that arrived while the last attempt was unwinding.
                                if (!savedDuringPass) { draining = false; return; }
                                retries = 0;
                            }
                        }
                    }
                    await Task.Delay(ContentionDelays[retries++], token).ConfigureAwait(false);
                }
            }
            catch (Exception error)
            {
                if (Volatile.Read(ref disposed) == 0)
                    failure = new InvalidOperationException(encoder == null ? Unavailable : IndexError, error);
            }
        }

        private void DrainSaves(CancellationToken token, ref int retries)
        {
            while (true)
            {
                CheckActive(token);
                Guid? memory = null;
                long turn = 0;
                lock (queueGate)
                {
                    if (queuedMemories.Count != 0)
                    {
                        memory = queuedMemories.First();
                        queuedMemories.Remove(memory.Value);
                    }
                    else if (queuedTurns.Count != 0)
                    {
                        turn = queuedTurns.First();
                        queuedTurns.Remove(turn);
                    }
                    else
                    {
                        recovering = false;
                        draining = false;
                        return;
                    }
                }
                try
                {
                    if (memory.HasValue) FillMemory(memory.Value, token); else FillTurn(turn, token);
                    retries = 0;
                }
                catch (HistoryDatabase.ContentionException)
                {
                    lock (queueGate)
                    {
                        if (memory.HasValue) queuedMemories.Add(memory.Value); else queuedTurns.Add(turn);
                    }
                    throw;
                }
            }
        }

        private void FillMemory(Guid id, CancellationToken token)
        {
            operation.Wait(token);
            try
            {
                CheckActive(token);
                index.FillMemory(id, text => Encode(text, false, token), () => CheckActive(token));
            }
            finally { operation.Release(); }
        }

        private void FillTurn(long id, CancellationToken token)
        {
            operation.Wait(token);
            try
            {
                CheckActive(token);
                index.FillTurnExcerpt(id, text => Encode(text, false, token), () => CheckActive(token));
            }
            finally { operation.Release(); }
        }

        private void LoadEncoder(CancellationToken token)
        {
            operation.Wait(token);
            try
            {
                CheckActive(token);
                // The production base directory is bin. Do not probe by name or use the working directory.
                string path = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Vega.Gemma.dll"));
                if (!File.Exists(path)) throw new FileNotFoundException(Unavailable, path);
                var assembly = Assembly.LoadFrom(path);
                if (!string.Equals(path, assembly.Location, StringComparison.OrdinalIgnoreCase))
                    throw new FileLoadException(Unavailable, path);
                var type = assembly.GetType("Vega.GemmaEncoder", true);
                if (!typeof(IDisposable).IsAssignableFrom(type)) throw new TypeLoadException(Unavailable);
                var method = type.GetMethod("Encode", new[] { typeof(string), typeof(bool), typeof(CancellationToken) });
                var instance = (IDisposable)Activator.CreateInstance(type);
                try
                {
                    encode = (Func<string, bool, CancellationToken, float[]>)Delegate.CreateDelegate(
                        typeof(Func<string, bool, CancellationToken, float[]>), instance, method);
                    encoder = instance;
                }
                catch { instance.Dispose(); throw; }
            }
            finally { operation.Release(); }
        }

        private float[] Encode(string text, bool query, CancellationToken token)
        {
            CheckActive(token);
            var result = encode(text, query, token);
            CheckActive(token);
            return result;
        }

        private void CheckActive(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Volatile.Read(ref disposed) != 0) throw new OperationCanceledException();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            MemoryStore.MemorySaved -= OnMemorySaved;
            HistoryStore.TurnSaved -= OnTurnSaved;
            // Cancellation can call into ONNX. Never cancel there or wait for its lock on the UI thread.
            Task.Run(() => {
                try { lifetime.Cancel(); }
                finally
                {
                    operation.Wait();
                    try { if (encoder != null) encoder.Dispose(); }
                    finally { operation.Release(); }
                }
            });
        }
    }
}
