using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Vega
{
    internal sealed class PersonalMemory
    {
        internal PersonalMemory(Guid id, string text) { Id = id; Text = text; }
        public Guid Id { get; private set; }
        public string Text { get; private set; }
        public bool IsReadable { get { return Text != null; } }
    }

    internal sealed class MemoryStore
    {
        public const int MaxItems = 32;
        public const int MaxTextLength = 500;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string path;
        private static long revision;

        internal static event Action<string, Guid> MemorySaved;
        internal string DatabasePath { get { return path; } }

        internal static long Revision { get { return Interlocked.Read(ref revision); } }

        public MemoryStore(string path) { this.path = Path.GetFullPath(path); }

        public static MemoryStore ForCurrentUser()
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrEmpty(folder)) throw new IOException("No se encontró la carpeta de datos del usuario.");
            return new MemoryStore(Path.Combine(folder, "Vega", "memories.sqlite3"));
        }

        // Unreadable records retain their IDs for management. Consumers must check IsReadable before using Text.
        public PersonalMemory[] List()
        {
            if (!Exists()) return new PersonalMemory[0];
            var memories = new List<PersonalMemory>();
            // Read/write access allows SQLite to recover a hot journal without creating a database on read.
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            // An invalid key cannot safely identify a record for editing or deletion.
            using (var query = db.Prepare("SELECT id, text FROM memories WHERE typeof(id) = 'blob' " +
                "AND length(id) = 16 ORDER BY rowid LIMIT ?1"))
            {
                query.Bind(1, MaxItems + 1);
                while (query.Read())
                {
                    if (memories.Count == MaxItems) throw new InvalidDataException("Hay demasiados recuerdos guardados.");
                    memories.Add(new PersonalMemory(new Guid(query.Blob(0)), ReadText(query, 1)));
                }
            }
            return memories.ToArray();
        }

        public Guid Add(string text)
        {
            var encrypted = Protect(text);
            Guid id = Guid.NewGuid();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.Create))
            {
                db.Execute("BEGIN IMMEDIATE");
                db.Execute("CREATE TABLE IF NOT EXISTS memories (id BLOB NOT NULL PRIMARY KEY " +
                    "CHECK(typeof(id) = 'blob' AND length(id) = 16), text BLOB NOT NULL)");
                using (var insert = db.Prepare("INSERT INTO memories(id, text) SELECT ?1, ?2 " +
                    "WHERE (SELECT COUNT(*) FROM memories) < ?3"))
                {
                    insert.Bind(1, id.ToByteArray());
                    insert.Bind(2, encrypted);
                    insert.Bind(3, MaxItems);
                    insert.Execute();
                    if (!db.Changed) throw new InvalidOperationException("Puedes guardar hasta " + MaxItems + " recuerdos. Elimina uno antes de añadir otro.");
                }
                db.Execute("COMMIT");
                Interlocked.Increment(ref revision);
            }
            NotifySaved(id);
            return id;
        }

        public bool Edit(Guid id, string text)
        {
            var encrypted = Protect(text);
            if (!Exists()) return false;
            var key = id.ToByteArray();
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            {
                db.Execute("BEGIN IMMEDIATE");
                using (var read = db.Prepare("SELECT text FROM memories WHERE id = ?1"))
                {
                    read.Bind(1, key);
                    if (!read.Read()) return false;
                    if (ReadText(read, 0) == null)
                        throw new InvalidDataException("No se pudo leer este recuerdo. Puedes eliminarlo.");
                }
                using (var update = db.Prepare("UPDATE memories SET text = ?2 WHERE id = ?1"))
                {
                    update.Bind(1, key);
                    update.Bind(2, encrypted);
                    update.Execute();
                }
                db.Execute("COMMIT");
                Interlocked.Increment(ref revision);
            }
            NotifySaved(id);
            return true;
        }

        private void NotifySaved(Guid id)
        {
            var saved = MemorySaved;
            if (saved != null) saved(path, id);
        }

        public bool Delete(Guid id)
        {
            if (!Exists()) return false;
            using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
            using (var delete = db.Prepare("DELETE FROM memories WHERE id = ?1"))
            {
                delete.Bind(1, id.ToByteArray());
                delete.Execute();
                bool deleted = db.Changed;
                if (deleted) Interlocked.Increment(ref revision);
                return deleted;
            }
        }

        internal static bool IsStorageError(Exception error)
        {
            return error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
                error is SecurityException || error is CryptographicException || error is DllNotFoundException ||
                error is EntryPointNotFoundException;
        }

        private bool Exists()
        {
            try { File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static string TextProblem(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "El recuerdo no puede estar vacío.";
            if (text.Length > MaxTextLength) return "El recuerdo no puede superar " + MaxTextLength + " unidades UTF-16.";
            return null;
        }

        private static byte[] Protect(string text)
        {
            string problem = TextProblem(text);
            if (problem != null) throw new ArgumentException(problem);
            byte[] bytes;
            try { bytes = Utf8.GetBytes(text); }
            catch (EncoderFallbackException) { throw new ArgumentException("El recuerdo contiene texto no válido."); }
            return ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
        }

        private static string ReadText(HistoryDatabase.Statement row, int column)
        {
            try
            {
                string text = Utf8.GetString(ProtectedData.Unprotect(row.Blob(column), null, DataProtectionScope.CurrentUser));
                return TextProblem(text) == null ? text : null;
            }
            catch (IOException) { return null; }
            catch (CryptographicException) { return null; }
            catch (DecoderFallbackException) { return null; }
        }
    }
}
