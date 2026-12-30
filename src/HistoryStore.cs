using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Vega
{
    internal sealed class HistoryThread
    {
        public HistoryThread(ChatProvider provider, string modelId, Tuple<string, string>[] turns)
            : this(provider, modelId, turns, null) { }

        internal HistoryThread(ChatProvider provider, string modelId, Tuple<string, string>[] turns, long? lastTurnId)
        {
            Provider = provider;
            ModelId = modelId;
            Turns = turns;
            LastTurnId = lastTurnId;
        }

        public ChatProvider Provider { get; private set; }
        public string ModelId { get; private set; }
        public Tuple<string, string>[] Turns { get; private set; }
        public long? LastTurnId { get; private set; }
    }

    internal sealed class HistoryThreadSummary
    {
        public HistoryThreadSummary(Guid id, DateTime updatedUtc, string firstQuestion)
        {
            Id = id;
            UpdatedUtc = updatedUtc;
            FirstQuestion = firstQuestion;
        }

        public Guid Id { get; private set; }
        public DateTime UpdatedUtc { get; private set; }
        // Null when the preview is empty or DPAPI cannot decrypt it; the thread ID remains usable.
        public string FirstQuestion { get; private set; }
    }

    internal sealed class HistoryPassage
    {
        public HistoryPassage(long id, string text)
        {
            Id = id;
            Text = text;
        }

        public long Id { get; private set; }
        // Null when either field is unreadable; the turn ID still advances the cursor.
        public string Text { get; private set; }
    }

    internal sealed class HistoryStore
    {
        private const int MaxSearchPageSize = 32;
        private const int MaxSearchTextLength = 500;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string path;

        internal static event Action<string, long> TurnSaved;
        internal string DatabasePath { get { return path; } }

        public HistoryStore(string path)
        {
            this.path = Path.GetFullPath(path);
        }

        public static HistoryStore ForCurrentUser()
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrEmpty(folder)) throw new IOException("No se encontró la carpeta de datos del usuario.");
            return new HistoryStore(Path.Combine(folder, "Vega", "history.sqlite3"));
        }

        public HistoryThreadSummary[] ListThreads()
        {
            if (!Exists()) return new HistoryThreadSummary[0];
            var threads = new List<HistoryThreadSummary>();
            // SQLite needs write access to recover a hot journal even for a SELECT.
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            using (var query = db.Prepare(
                "SELECT t.id, t.updated, first.question, first.question IS X'' FROM threads t JOIN turns first ON first.id = " +
                "(SELECT id FROM turns WHERE thread_id = t.id ORDER BY id LIMIT 1) ORDER BY t.last_turn DESC"))
            {
                while (query.Read())
                    threads.Add(new HistoryThreadSummary(new Guid(query.Blob(0)),
                        new DateTime(query.Integer(1), DateTimeKind.Utc),
                        query.Integer(3) != 0 ? null : UnprotectPreview(query.Blob(2))));
            }
            return threads.ToArray();
        }

        public HistoryPassage[] ReadSearchPage(long? beforeId, int limit)
        {
            if (limit <= 0) throw new ArgumentOutOfRangeException("limit");
            if (!Exists()) return new HistoryPassage[0];
            var passages = new List<HistoryPassage>();
            // Use the rowid (id) range directly, even if the cursor turn has been deleted.
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            using (var query = db.Prepare("SELECT id, question, answer FROM turns " +
                (beforeId.HasValue ? "WHERE id < ?2 " : "") + "ORDER BY id DESC LIMIT ?1"))
            {
                query.Bind(1, Math.Min(limit, MaxSearchPageSize));
                if (beforeId.HasValue) query.Bind(2, beforeId.Value);
                while (query.Read())
                    passages.Add(new HistoryPassage(query.Integer(0), ReadSearchText(query)));
            }
            return passages.ToArray();
        }

        public HistoryThread ReadThread(Guid id)
        {
            if (!Exists()) return null;
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            using (var query = db.Prepare(
                "SELECT t.provider, t.model, p.question, p.answer, p.id FROM threads t JOIN turns p ON p.thread_id = t.id " +
                "WHERE t.id = ?1 ORDER BY p.id"))
            {
                query.Bind(1, id.ToByteArray());
                if (!query.Read()) return null;
                string owner = Unprotect(query.Blob(0));
                if (owner != "Magnitude" && owner != "Ollama") throw new IOException("El historial no es válido.");
                var provider = owner == "Ollama" ? ChatProvider.Ollama : ChatProvider.Magnitude;
                string modelId = Unprotect(query.Blob(1));
                var turns = new List<Tuple<string, string>>();
                long lastTurnId;
                do
                {
                    turns.Add(Tuple.Create(Unprotect(query.Blob(2)), Unprotect(query.Blob(3))));
                    lastTurnId = query.Integer(4);
                }
                while (query.Read());
                return new HistoryThread(provider, modelId, turns.ToArray(), lastTurnId);
            }
        }

        public Guid CreateThread(ChatProvider provider, string modelId, string question, string answer)
        {
            long turnId;
            return CreateThread(provider, modelId, question, answer, out turnId);
        }

        public Guid CreateThread(ChatProvider provider, string modelId, string question, string answer, out long turnId)
        {
            if (provider != ChatProvider.Magnitude && provider != ChatProvider.Ollama)
                throw new ArgumentOutOfRangeException("provider");
            if (string.IsNullOrWhiteSpace(modelId)) throw new ArgumentException("Indica un modelo.", "modelId");
            var owner = Protect(provider == ChatProvider.Ollama ? "Ollama" : "Magnitude", "provider");
            var model = Protect(modelId, "modelId");
            var prompt = Protect(question, "question");
            var reply = Protect(answer, "answer");
            var id = Guid.NewGuid();
            var key = id.ToByteArray();
            long savedTurnId;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.Create))
            {
                // Both the thread and its first complete pair become visible together.
                db.Execute("BEGIN IMMEDIATE");
                db.Execute("CREATE TABLE IF NOT EXISTS threads (id BLOB NOT NULL PRIMARY KEY, " +
                    "provider BLOB NOT NULL, model BLOB NOT NULL, updated INTEGER NOT NULL, last_turn INTEGER NOT NULL)");
                db.Execute("CREATE TABLE IF NOT EXISTS turns (id INTEGER PRIMARY KEY, thread_id BLOB NOT NULL " +
                    "REFERENCES threads(id) ON DELETE CASCADE, question BLOB NOT NULL, answer BLOB NOT NULL)");
                db.Execute("CREATE INDEX IF NOT EXISTS turns_thread ON turns(thread_id, id)");
                using (var write = db.Prepare(
                    "INSERT INTO threads (id, provider, model, updated, last_turn) VALUES (?1, ?2, ?3, 0, 0)"))
                {
                    write.Bind(1, key);
                    write.Bind(2, owner);
                    write.Bind(3, model);
                    write.Execute();
                }
                savedTurnId = WriteTurn(db, key, prompt, reply).Value;
                db.Execute("COMMIT");
            }
            turnId = savedTurnId;
            NotifySaved(turnId);
            return id;
        }

        // A missing ID is never recreated, including when a thread was deleted by another store.
        public bool AppendTurn(Guid id, string question, string answer)
        {
            long? turnId;
            return AppendTurn(id, question, answer, out turnId);
        }

        public bool AppendTurn(Guid id, string question, string answer, out long? turnId)
        {
            var prompt = Protect(question, "question");
            var reply = Protect(answer, "answer");
            turnId = null;
            if (!Exists()) return false;
            long? savedTurnId;
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            {
                db.Execute("BEGIN IMMEDIATE");
                savedTurnId = WriteTurn(db, id.ToByteArray(), prompt, reply);
                db.Execute("COMMIT");
            }
            turnId = savedTurnId;
            NotifySaved(turnId);
            return turnId.HasValue;
        }

        public bool TryReplaceLastAnswer(Guid id, long turnId, string expectedQuestion, string expectedAnswer, string answer)
        {
            return ReplaceLastTurn(id, turnId, expectedQuestion, expectedAnswer, null, answer);
        }

        // Replace the last persisted exchange only if it still matches the caller's snapshot.
        public bool TryReplaceLastTurn(Guid id, long turnId, string expectedQuestion, string expectedAnswer,
            string question, string answer)
        {
            if (question == null) throw new ArgumentNullException("question");
            return ReplaceLastTurn(id, turnId, expectedQuestion, expectedAnswer, question, answer);
        }

        private bool ReplaceLastTurn(Guid id, long turnId, string expectedQuestion, string expectedAnswer,
            string question, string answer)
        {
            if (expectedQuestion == null) throw new ArgumentNullException("expectedQuestion");
            if (expectedAnswer == null) throw new ArgumentNullException("expectedAnswer");
            if (answer == null) throw new ArgumentNullException("answer");
            if (turnId <= 0 || !Exists()) return false;

            bool replaceQuestion = question != null && question != expectedQuestion;
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            {
                db.Execute("BEGIN IMMEDIATE");
                using (var current = db.Prepare("SELECT p.question, p.answer FROM threads t JOIN turns p " +
                    "ON p.thread_id = t.id AND p.id = t.last_turn WHERE t.id = ?1 AND p.id = ?2 " +
                    "AND p.id = (SELECT MAX(id) FROM turns WHERE thread_id = t.id)"))
                {
                    current.Bind(1, id.ToByteArray());
                    current.Bind(2, turnId);
                    if (!current.Read() || Unprotect(current.Blob(0)) != expectedQuestion ||
                        Unprotect(current.Blob(1)) != expectedAnswer || (!replaceQuestion && answer == expectedAnswer)) return false;
                }
                // Keep the original turn and activity metadata. The existing vector UPDATE trigger
                // invalidates any cached vector in the same transaction, before reindexing is queued.
                using (var update = db.Prepare(replaceQuestion
                    ? "UPDATE turns SET answer = ?2, question = ?3 WHERE id = ?1"
                    : "UPDATE turns SET answer = ?2 WHERE id = ?1"))
                {
                    update.Bind(1, turnId);
                    update.Bind(2, Protect(answer, "answer"));
                    if (replaceQuestion) update.Bind(3, Protect(question, "question"));
                    update.Execute();
                }
                if (!db.Changed) return false;
                db.Execute("COMMIT");
            }
            NotifySaved(turnId);
            return true;
        }

        private void NotifySaved(long? id)
        {
            var saved = TurnSaved;
            if (id.HasValue && saved != null) saved(path, id.Value);
        }

        public bool DeleteThread(Guid id)
        {
            if (!Exists()) return false;
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            using (var delete = db.Prepare("DELETE FROM threads WHERE id = ?1"))
            {
                delete.Bind(1, id.ToByteArray());
                delete.Execute();
                return db.Changed;
            }
        }

        private static long? WriteTurn(HistoryDatabase db, byte[] key, byte[] question, byte[] answer)
        {
            using (var insert = db.Prepare("INSERT INTO turns (thread_id, question, answer) " +
                "SELECT id, ?2, ?3 FROM threads WHERE id = ?1"))
            {
                insert.Bind(1, key);
                insert.Bind(2, question);
                insert.Bind(3, answer);
                insert.Execute();
            }
            if (!db.Changed) return null;
            using (var update = db.Prepare(
                "UPDATE threads SET updated = ?2, last_turn = last_insert_rowid() WHERE id = ?1"))
            {
                update.Bind(1, key);
                update.Bind(2, DateTime.UtcNow.Ticks);
                update.Execute();
            }
            using (var row = db.Prepare("SELECT last_insert_rowid()"))
                return row.Read() ? (long?)row.Integer(0) : null;
        }

        private bool Exists()
        {
            try { File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static byte[] Protect(string value, string parameter)
        {
            if (value == null) throw new ArgumentNullException(parameter);
            return ProtectedData.Protect(Utf8.GetBytes(value), null, DataProtectionScope.CurrentUser);
        }

        private static string ReadSearchText(HistoryDatabase.Statement turn)
        {
            string question, answer;
            try
            {
                question = Unprotect(turn.Blob(1));
                answer = Unprotect(turn.Blob(2));
            }
            catch (CryptographicException) { return null; }
            catch (DecoderFallbackException) { return null; }
            catch (IOException) { return null; } // Blob rejects missing or malformed fields.

            return SearchExcerpt(question, answer);
        }

        internal static string SearchExcerpt(string question, string answer)
        {
            if (question.Length == 0) return Excerpt(answer, MaxSearchTextLength);
            if (answer.Length == 0) return Excerpt(question, MaxSearchTextLength);
            // Reserve room for each side, giving unused space to the other.
            int budget = MaxSearchTextLength - 1; // Newline between question and answer.
            question = Excerpt(question, budget - Math.Min(answer.Length, budget / 2));
            return question + "\n" + Excerpt(answer, budget - question.Length);
        }

        private static string Excerpt(string value, int limit)
        {
            if (value.Length <= limit) return value;
            if (char.IsHighSurrogate(value[limit - 1])) limit--;
            return value.Substring(0, limit);
        }

        private static string UnprotectPreview(byte[] value)
        {
            try { return Unprotect(value); }
            catch (CryptographicException) { return null; }
        }

        private static string Unprotect(byte[] value)
        {
            return Utf8.GetString(ProtectedData.Unprotect(value, null, DataProtectionScope.CurrentUser));
        }
    }
}
