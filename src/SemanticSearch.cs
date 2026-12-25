using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Vega
{
    internal static class SemanticSearch
    {
        internal const string EmbeddedModel = "vega://embeddinggemma";
        internal static volatile Func<string, bool, CancellationToken, Task<string[]>> EmbeddedLookup = null;

        private const int BatchSize = 16;
        private const int ExcerptLimit = 500;
        private const double RelevanceFloor = 0.5;

        internal static Task<string[]> FindAsync(LocalChat chat, MemoryStore memories, HistoryStore history,
            string model, string query, bool automatic, CancellationToken token)
        {
            // SQLite and DPAPI are synchronous. Even the first page must stay off the UI thread.
            return Task.Run(async delegate {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(query)) return new string[0];
                string prompt = query.Trim();
                if (prompt.Length > ExcerptLimit)
                    throw new InvalidOperationException("La consulta de búsqueda supera las 500 unidades UTF-16.");
                if (model == EmbeddedModel)
                {
                    var lookup = EmbeddedLookup;
                    if (lookup == null)
                        throw new InvalidOperationException("EmbeddingGemma local no está disponible. Revisa su instalación y la configuración de Vega.");
                    return await lookup(prompt, automatic, token).ConfigureAwait(false);
                }
                int limit = automatic ? 3 : 5;
                var best = new List<Tuple<double, string>>(limit);
                var batch = new List<Tuple<string, string>>(BatchSize);
                foreach (var candidate in Candidates(memories, history, automatic, token))
                {
                    token.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(candidate.Item2)) continue;
                    batch.Add(candidate);
                    if (batch.Count != BatchSize) continue;
                    await RankAsync(chat, model, prompt, batch, best, limit, token).ConfigureAwait(false);
                    batch.Clear();
                }
                if (batch.Count != 0)
                    await RankAsync(chat, model, prompt, batch, best, limit, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return best.Select(result => result.Item2).ToArray();
            }, token);
        }

        private static IEnumerable<Tuple<string, string>> Candidates(MemoryStore memories, HistoryStore history,
            bool automatic, CancellationToken token)
        {
            foreach (var memory in memories.List())
                yield return Tuple.Create("Recuerdo: ", memory.Text);

            long? before = null;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var page = history.ReadSearchPage(before, BatchSize);
                foreach (var turn in page)
                    yield return Tuple.Create("Historial: ", turn.Text);
                if (automatic || page.Length < BatchSize) yield break;
                before = page[page.Length - 1].Id;
            }
        }

        private static async Task RankAsync(LocalChat chat, string model, string query, List<Tuple<string, string>> batch,
            List<Tuple<double, string>> best, int limit, CancellationToken token)
        {
            var texts = batch.Select(candidate => Excerpt(candidate.Item2)).ToArray();
            token.ThrowIfCancellationRequested();
            var scores = await chat.ScoreAsync(model, query, texts, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < scores.Length; i++)
            {
                double score = scores[i];
                if (score < RelevanceFloor) continue;
                // Equal scores retain source order (history is newest first).
                int index = best.FindIndex(result => score > result.Item1);
                if (index < 0) index = best.Count;
                if (index >= limit) continue;
                if (best.Count == limit) best.RemoveAt(limit - 1);
                best.Insert(index, Tuple.Create(score, batch[i].Item1 + texts[i]));
            }
        }

        private static string Excerpt(string text)
        {
            if (text.Length <= ExcerptLimit) return text;
            int end = ExcerptLimit - (char.IsHighSurrogate(text[ExcerptLimit - 1]) ? 1 : 0);
            return text.Substring(0, end);
        }
    }
}
