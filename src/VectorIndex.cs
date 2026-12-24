using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Vega
{
    // One encrypted vector per source row; this component never schedules or runs inference on reads.
    internal sealed class VectorIndex
    {
        private const int Dimensions = 768;
        private const int VectorBytes = Dimensions * sizeof(float);
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        private readonly Source memories, turns;
        private readonly string encoderRevision;

        // The revision must pin both the model artifacts and the document input/preprocessing policy.
        public VectorIndex(string memoryPath, string historyPath, string encoderRevision)
        {
            if (string.IsNullOrWhiteSpace(encoderRevision)) throw new ArgumentException("Indica la revisión del codificador.", "encoderRevision");
            this.encoderRevision = encoderRevision;
            memories = new Source(memoryPath, "memories", "memory_vectors", false, "text");
            turns = new Source(historyPath, "turns", "turn_vectors", true, "question", "answer", "thread_id");
        }

        public float[] ReadMemory(Guid id) { string text; return Read(memories, id.ToByteArray(), false, out text); }
        public float[] ReadTurn(long id) { string text; return Read(turns, BitConverter.GetBytes(id), false, out text); }
        public float[] ReadMemory(Guid id, out string text) { return Read(memories, id.ToByteArray(), true, out text); }
        public float[] ReadTurn(long id, out string text) { return Read(turns, BitConverter.GetBytes(id), true, out text); }

        // True if already valid or stored; false if missing, unreadable, or changed during inference.
        // Call only from background indexing. No connection is held while the encoder runs.
        public bool FillMemory(Guid id, Func<string, float[]> encode, Action checkActive = null)
        { return Fill(memories, id.ToByteArray(), encode, false, checkActive); }
        public bool FillTurn(long id, Func<string, float[]> encode)
        { return Fill(turns, BitConverter.GetBytes(id), encode, false, null); }
        public bool FillTurnExcerpt(long id, Func<string, float[]> encode, Action checkActive)
        { return Fill(turns, BitConverter.GetBytes(id), encode, true, checkActive); }

        private float[] Read(Source source, byte[] key, bool includeText, out string text)
        {
            text = null;
            byte[][] fields;
            float[] vector;
            using (var db = OpenExisting(source.Path))
            {
                if (db == null || !HasTable(db, source.Vectors)) return null;
                using (var row = Select(db, source, key, " JOIN " + source.Vectors + " v ON v.id = s.id", "v.vector"))
                {
                    if (!row.Read()) return null;
                    fields = ReadFields(row, source);
                    if (fields == null) return null;
                    vector = Decode(row, fields.Length, Entropy(source, key, fields));
                }
            }
            // Use the same ciphertext snapshot that authenticated the vector, even if the source changed since.
            if (includeText && vector != null) text = DocumentText(source, fields, true);
            return vector;
        }

        private bool Fill(Source source, byte[] key, Func<string, float[]> encode, bool excerpt, Action checkActive)
        {
            if (encode == null) throw new ArgumentNullException("encode");
            byte[][] fields;
            byte[] entropy;
            using (var db = OpenExisting(source.Path))
            {
                if (db == null || !HasTable(db, source.Table)) return false;
                bool hasIndex = HasTable(db, source.Vectors);
                using (var row = Select(db, source, key,
                    hasIndex ? " LEFT JOIN " + source.Vectors + " v ON v.id = s.id" : "",
                    hasIndex ? "v.vector" : "NULL"))
                {
                    if (!row.Read()) return false;
                    fields = ReadFields(row, source);
                    if (fields == null) return false;
                    entropy = Entropy(source, key, fields);
                    if (hasIndex && Decode(row, fields.Length, entropy) != null) return true;
                }
            }

            string text = DocumentText(source, fields, excerpt);
            if (text == null) return false;
            var bytes = PackNormalized(encode(text));
            byte[] protectedVector;
            try { protectedVector = ProtectedData.Protect(bytes, entropy, DataProtectionScope.CurrentUser); }
            finally { Array.Clear(bytes, 0, bytes.Length); }

            if (checkActive != null) checkActive();
            using (var db = OpenExisting(source.Path))
            {
                if (db == null) return false;
                db.Execute("BEGIN IMMEDIATE");
                if (!HasTable(db, source.Table)) return false;
                EnsureIndex(db, source);
                // Compare every protected source field under the write lock. A reused turn ID or
                // edit while the encoder ran must not overwrite the current source's vector.
                string matches = string.Concat(source.Fields.Select((field, i) => " AND " + field + " = ?" + (i + 3)));
                using (var write = db.Prepare("INSERT OR REPLACE INTO " + source.Vectors + " (id, vector) " +
                    "SELECT id, ?2 FROM " + source.Table + " WHERE id = ?1" + matches))
                {
                    source.BindKey(write, key);
                    write.Bind(2, protectedVector);
                    for (int i = 0; i < fields.Length; i++) write.Bind(i + 3, fields[i]);
                    write.Execute();
                }
                if (!db.Changed) return false;
                if (checkActive != null) checkActive();
                db.Execute("COMMIT");
                return true;
            }
        }

        private static HistoryDatabase OpenExisting(string path)
        {
            try { File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            // As in the source stores, permit hot-journal recovery without creating a database.
            return new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite);
        }

        private static bool HasTable(HistoryDatabase db, string name)
        {
            using (var query = db.Prepare("SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = '" + name + "'"))
                return query.Read();
        }

        private static void EnsureIndex(HistoryDatabase db, Source source)
        {
            db.Execute("CREATE TABLE IF NOT EXISTS " + source.Vectors + " (id " +
                (source.IsTurn ? "INTEGER" : "BLOB") + " NOT NULL PRIMARY KEY, vector BLOB NOT NULL)");
            foreach (var operation in new[] { "DELETE", "UPDATE" })
                db.Execute("CREATE TRIGGER IF NOT EXISTS " + source.Vectors + "_" + operation + " AFTER " +
                    operation + " ON " + source.Table + " BEGIN DELETE FROM " + source.Vectors + " WHERE id = OLD.id; END");
        }

        private static HistoryDatabase.Statement Select(HistoryDatabase db, Source source, byte[] key, string join, string vector)
        {
            var query = db.Prepare("SELECT s." + string.Join(", s.", source.Fields) + ", " + vector +
                " FROM " + source.Table + " s" + join + " WHERE s.id = ?1");
            try { source.BindKey(query, key); return query; }
            catch { query.Dispose(); throw; }
        }

        private static byte[][] ReadFields(HistoryDatabase.Statement row, Source source)
        {
            try
            {
                var result = new byte[source.Fields.Length][];
                for (int i = 0; i < result.Length; i++) result[i] = row.Blob(i);
                return result;
            }
            catch (IOException) { return null; } // A malformed source field is not indexable.
        }

        private static string DocumentText(Source source, byte[][] fields, bool excerpt)
        {
            try
            {
                string first = UnprotectText(fields[0]);
                if (!source.IsTurn)
                    return string.IsNullOrWhiteSpace(first) || first.Length > MemoryStore.MaxTextLength ? null : first;
                string second = UnprotectText(fields[1]);
                string text = excerpt ? HistoryStore.SearchExcerpt(first, second) :
                    first.Length == 0 ? second : second.Length == 0 ? first : first + "\n" + second;
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            catch (CryptographicException) { return null; }
            catch (DecoderFallbackException) { return null; }
        }

        private static string UnprotectText(byte[] field)
        {
            byte[] bytes = ProtectedData.Unprotect(field, null, DataProtectionScope.CurrentUser);
            try { return Utf8.GetString(bytes); }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }

        private byte[] Entropy(Source source, byte[] key, byte[][] fields)
        {
            // Frame the ciphertext, source identity and pinned revision. The digest is only DPAPI
            // entropy in memory; SQLite stores neither it nor any copy of the source fields here.
            using (var hash = SHA256.Create())
            using (var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write))
            using (var writer = new BinaryWriter(stream, Utf8))
            {
                writer.Write("Vega.VectorIndex.v1");
                writer.Write(source.Table);
                writer.Write(encoderRevision);
                writer.Write(key.Length);
                writer.Write(key);
                foreach (var field in fields) { writer.Write(field.Length); writer.Write(field); }
                writer.Flush();
                stream.FlushFinalBlock();
                return hash.Hash;
            }
        }

        private static float[] Decode(HistoryDatabase.Statement row, int column, byte[] entropy)
        {
            byte[] raw;
            try { raw = ProtectedData.Unprotect(row.Blob(column), entropy, DataProtectionScope.CurrentUser); }
            catch (IOException) { return null; }
            catch (CryptographicException) { return null; }
            try
            {
                if (raw.Length != VectorBytes) return null;
                var vector = new float[Dimensions];
                Buffer.BlockCopy(raw, 0, vector, 0, raw.Length);
                double norm = NormSquared(vector);
                return Math.Abs(norm - 1) <= 0.0001 ? vector : null;
            }
            finally { Array.Clear(raw, 0, raw.Length); }
        }

        private static byte[] PackNormalized(float[] vector)
        {
            double norm = NormSquared(vector);
            if (double.IsNaN(norm) || double.IsInfinity(norm) || norm <= 0)
                throw new ArgumentException("El vector debe contener 768 valores finitos y tener norma positiva.", "vector");
            double length = Math.Sqrt(norm);
            var normalized = new float[Dimensions];
            for (int i = 0; i < Dimensions; i++) normalized[i] = (float)(vector[i] / length);
            var bytes = new byte[VectorBytes];
            Buffer.BlockCopy(normalized, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private static double NormSquared(float[] vector)
        {
            if (vector == null || vector.Length != Dimensions) return double.NaN;
            double sum = 0;
            foreach (double value in vector) sum += value * value;
            return sum;
        }

        private sealed class Source
        {
            public readonly string Path, Table, Vectors;
            public readonly bool IsTurn;
            public readonly string[] Fields;

            public Source(string path, string table, string vectors, bool isTurn, params string[] fields)
            {
                Path = System.IO.Path.GetFullPath(path);
                Table = table;
                Vectors = vectors;
                IsTurn = isTurn;
                Fields = fields;
            }

            public void BindKey(HistoryDatabase.Statement statement, byte[] key)
            {
                if (IsTurn) statement.Bind(1, BitConverter.ToInt64(key, 0));
                else statement.Bind(1, key);
            }
        }
    }
}
