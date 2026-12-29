using System;
using System.IO;
using System.Linq;
using Vega;

internal static class VectorIndexTests
{
    private static int Main(string[] args)
    {
        Action<Fixture>[] cases = { Absent, Reopen, Invalidation, Binding, Corruption, InvalidVectors, ConcurrentMutation, AnswerReplacement };
        int failed = 0;
        foreach (var test in cases)
        {
            try { test(new Fixture(args[0], test.Method.Name)); Console.WriteLine("PASS " + test.Method.Name); }
            catch (Exception error) { failed++; Console.Error.WriteLine("FAIL " + test.Method.Name + ": " + error); }
        }
        Console.WriteLine("{0} passed, {1} failed", cases.Length - failed, failed);
        return failed == 0 ? 0 : 1;
    }

    private static void Absent(Fixture f)
    {
        var index = f.Open();
        var id = Guid.NewGuid();
        Equal(null, index.ReadMemory(id));
        Equal(null, index.ReadTurn(1));
        Equal(false, index.FillMemory(id, Unexpected));
        Equal(false, index.FillTurn(1, Unexpected));
        Equal(false, Directory.Exists(f.Root));
        id = f.Memories.Add("nuevo");
        Equal(null, index.ReadMemory(id));
        Equal(0L, Scalar(f.MemoryPath, "SELECT count(*) FROM sqlite_master WHERE name='memory_vectors'"));
    }

    private static void Reopen(Fixture f)
    {
        var id = f.Memories.Add("recuerdo sintético");
        var thread = f.History.CreateThread(ChatProvider.Magnitude, "modelo", "¿Pregunta?", "respuesta 😀");
        long turn = f.History.ReadSearchPage(null, 1).Single().Id;
        var memoryBlob = Blob(f.MemoryPath, "SELECT text FROM memories");
        var turnBlobs = new[] { "question", "answer", "thread_id" }.Select(c => Blob(f.HistoryPath, "SELECT " + c + " FROM turns")).ToArray();
        var index = f.Open();
        Equal(true, index.FillMemory(id, text => { Equal("recuerdo sintético", text); return Vector(3, 4); }));
        Equal(true, index.FillTurn(turn, text => { Equal("¿Pregunta?\nrespuesta 😀", text); return Vector(0, 7); }));
        index = f.Open();
        Equal(true, index.FillMemory(id, Unexpected));
        Equal(true, index.FillTurn(turn, Unexpected));
        Equal(0.6f, index.ReadMemory(id)[0]);
        Equal(0.8f, index.ReadMemory(id)[1]);
        Equal(1f, index.ReadTurn(turn)[1]);
        Equal(768, index.ReadTurn(turn).Length);
        Equal(true, memoryBlob.SequenceEqual(Blob(f.MemoryPath, "SELECT text FROM memories")));
        int i = 0;
        foreach (var field in new[] { "question", "answer", "thread_id" })
            Equal(true, turnBlobs[i++].SequenceEqual(Blob(f.HistoryPath, "SELECT " + field + " FROM turns")));
        Equal("recuerdo sintético", f.Memories.List().Single().Text);
        Equal(Tuple.Create("¿Pregunta?", "respuesta 😀"), f.History.ReadThread(thread).Turns.Single());
        var normalized = Vector(0.6f, 0.8f);
        var raw = new byte[normalized.Length * sizeof(float)];
        Buffer.BlockCopy(normalized, 0, raw, 0, raw.Length);
        Equal(false, raw.SequenceEqual(Blob(f.MemoryPath, "SELECT vector FROM memory_vectors")));
    }

    private static void Invalidation(Fixture f)
    {
        var index = f.Open();
        var id = f.Memories.Add("anterior");
        var keep = f.Memories.Add("conservar");
        Equal(true, index.FillMemory(id, _ => Vector(1, 0)));
        Equal(true, index.FillMemory(keep, _ => Vector(1, 0)));
        Equal(true, f.Memories.Edit(id, "actualizado"));
        Equal(null, index.ReadMemory(id));
        Equal(1L, Scalar(f.MemoryPath, "SELECT count(*) FROM memory_vectors"));
        Equal(true, index.FillMemory(id, text => { Equal("actualizado", text); return Vector(0, 1); }));
        Equal(1f, index.ReadMemory(id)[1]);
        Equal(true, f.Memories.Delete(id));
        Equal(null, index.ReadMemory(id));
        Equal(1L, Scalar(f.MemoryPath, "SELECT count(*) FROM memory_vectors"));
        Equal(1f, index.ReadMemory(keep)[0]);

        var thread = f.History.CreateThread(ChatProvider.Magnitude, "modelo", "primero", "uno");
        Equal(true, f.History.AppendTurn(thread, "segundo", "dos"));
        f.History.CreateThread(ChatProvider.Magnitude, "modelo", "tercero", "tres");
        var turns = f.History.ReadSearchPage(null, 3);
        foreach (var turn in turns) Equal(true, index.FillTurn(turn.Id, _ => Vector(1, 0)));
        Execute(f.HistoryPath, "UPDATE turns SET answer = (SELECT answer FROM turns ORDER BY id DESC LIMIT 1) WHERE id = " + turns[2].Id);
        Equal(null, index.ReadTurn(turns[2].Id));
        Equal(2L, Scalar(f.HistoryPath, "SELECT count(*) FROM turn_vectors"));
        Equal(true, index.FillTurn(turns[2].Id, text => { Equal("primero\ntres", text); return Vector(1, 0); }));
        Equal(true, f.History.DeleteThread(thread));
        Equal(null, index.ReadTurn(turns[1].Id));
        Equal(null, index.ReadTurn(turns[2].Id));
        Equal(1L, Scalar(f.HistoryPath, "SELECT count(*) FROM turn_vectors"));
        Equal(1f, index.ReadTurn(turns[0].Id)[0]);
    }

    private static void Binding(Fixture f)
    {
        var index = f.Open();
        var otherRevision = f.Open("model@rev2");
        Guid a = f.Memories.Add("mismo texto"), b = f.Memories.Add("mismo texto");
        Equal(true, index.FillMemory(a, _ => Vector(1, 0)));
        Equal(null, otherRevision.ReadMemory(a));
        var blob = Blob(f.MemoryPath, "SELECT vector FROM memory_vectors");
        Execute(f.MemoryPath, "UPDATE memories SET text = (SELECT text FROM memories WHERE id = ?1) WHERE id = ?2", a.ToByteArray(), b.ToByteArray());
        Execute(f.MemoryPath, "INSERT INTO memory_vectors(id, vector) VALUES (?1, ?2)", b.ToByteArray(), blob);
        Equal(null, index.ReadMemory(b));
        Equal(true, f.Memories.Edit(a, "texto diferente"));
        Execute(f.MemoryPath, "INSERT INTO memory_vectors(id, vector) VALUES (?1, ?2)", a.ToByteArray(), blob);
        Equal(null, index.ReadMemory(a));
        Equal(true, otherRevision.FillMemory(a, text => { Equal("texto diferente", text); return Vector(0, 1); }));
        Equal(1f, otherRevision.ReadMemory(a)[1]);
        Equal(null, index.ReadMemory(a));
    }

    private static void Corruption(Fixture f)
    {
        var id = f.Memories.Add("reparable");
        var index = f.Open();
        Equal(true, index.FillMemory(id, _ => Vector(1, 0)));
        foreach (var bad in new[] { "X'00'", "X''", "'not a blob'" })
        {
            Execute(f.MemoryPath, "UPDATE memory_vectors SET vector = " + bad);
            Equal(null, index.ReadMemory(id));
            Equal(true, index.FillMemory(id, text => { Equal("reparable", text); return Vector(0, 1); }));
            Equal(1f, index.ReadMemory(id)[1]);
        }
        Execute(f.MemoryPath, "UPDATE memories SET text = X'00'");
        Equal(null, index.ReadMemory(id));
        Equal(false, index.FillMemory(id, Unexpected));
        Equal(0L, Scalar(f.MemoryPath, "SELECT count(*) FROM memory_vectors"));
    }

    private static void InvalidVectors(Fixture f)
    {
        var index = f.Open();
        var id = f.Memories.Add("candidato");
        var keep = f.Memories.Add("conservar");
        Equal(true, index.FillMemory(keep, _ => Vector(1, 0)));
        var original = Blob(f.MemoryPath, "SELECT vector FROM memory_vectors");
        foreach (var invalid in new[] { null, new float[767], Vector(0, 0), Vector(float.NaN, 1), Vector(float.PositiveInfinity, 1) })
        {
            try { index.FillMemory(id, _ => invalid); throw new Exception("Accepted an invalid vector"); }
            catch (ArgumentException error) { Equal("vector", error.ParamName); }
            Equal(null, index.ReadMemory(id));
            Equal(1L, Scalar(f.MemoryPath, "SELECT count(*) FROM memory_vectors"));
            Equal(true, original.SequenceEqual(Blob(f.MemoryPath, "SELECT vector FROM memory_vectors")));
            Equal("candidato", f.Memories.List().Single(m => m.Id == id).Text);
        }
    }

    private static void ConcurrentMutation(Fixture f)
    {
        var index = f.Open();
        var id = f.Memories.Add("versión anterior");
        Equal(false, index.FillMemory(id, text => {
            Equal("versión anterior", text);
            Equal(true, f.Memories.Edit(id, "versión nueva"));
            Equal(true, f.Open().FillMemory(id, _ => Vector(0, 1)));
            return Vector(1, 0);
        }));
        Equal(1f, index.ReadMemory(id)[1]);
        var thread = f.History.CreateThread(ChatProvider.Magnitude, "modelo", "borrar", "respuesta");
        long turn = f.History.ReadSearchPage(null, 1).Single().Id;
        Equal(false, index.FillTurn(turn, text => {
            Equal("borrar\nrespuesta", text);
            Equal(true, f.History.DeleteThread(thread));
            f.History.CreateThread(ChatProvider.Magnitude, "modelo", "reemplazo", "respuesta");
            return Vector(1, 0);
        }));
        Equal(turn, f.History.ReadSearchPage(null, 1).Single().Id);
        Equal(null, index.ReadTurn(turn));
        Equal(true, index.FillTurn(turn, text => { Equal("reemplazo\nrespuesta", text); return Vector(0, 1); }));
        Equal(1f, index.ReadTurn(turn)[1]);
    }

    private static void AnswerReplacement(Fixture f)
    {
        var index = f.Open();
        Guid thread = f.History.CreateThread(ChatProvider.Magnitude, "modelo", "pregunta", "anterior");
        long turn = f.History.ReadSearchPage(null, 1).Single().Id;
        f.History.CreateThread(ChatProvider.Magnitude, "modelo", "otra", "respuesta");
        long other = f.History.ReadSearchPage(null, 1).Single().Id;
        Equal(true, index.FillTurn(turn, _ => Vector(1, 0)));
        Equal(true, index.FillTurn(other, _ => Vector(1, 0)));

        Equal(false, f.History.TryReplaceLastAnswer(thread, turn, "pregunta", "anterior", "anterior"));
        string text;
        Equal(1f, index.ReadTurn(turn, out text)[0]);
        Equal("pregunta\nanterior", text);
        Equal(true, f.History.TryReplaceLastAnswer(thread, turn, "pregunta", "anterior", "nueva"));
        Equal(null, index.ReadTurn(turn, out text));
        Equal(null, text);
        Equal(1f, index.ReadTurn(other)[0]);

        Equal(false, index.FillTurnExcerpt(turn, document => {
            Equal("pregunta\nnueva", document);
            Equal(true, f.History.TryReplaceLastAnswer(thread, turn, "pregunta", "nueva", "elegida"));
            return Vector(1, 0);
        }, null));
        index = f.Open();
        Equal(null, index.ReadTurn(turn, out text));
        Equal(null, text);
        Equal(true, index.FillTurnExcerpt(turn, document => {
            Equal("pregunta\nelegida", document);
            return Vector(0, 1);
        }, null));
        Equal(1f, index.ReadTurn(turn, out text)[1]);
        Equal("pregunta\nelegida", text);
    }

    private static float[] Unexpected(string text) { throw new Exception("Unexpected encoding: " + text); }
    private static float[] Vector(float a, float b) { var value = new float[768]; value[0] = a; value[1] = b; return value; }
    private static void Equal<T>(T expected, T actual)
    {
        if (!object.Equals(expected, actual)) throw new Exception(string.Format("Expected [{0}], got [{1}]", expected, actual));
    }

    private static byte[] Blob(string path, string sql)
    {
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadOnly))
        using (var stmt = db.Prepare(sql)) { Equal(true, stmt.Read()); return stmt.Blob(0); }
    }

    private static long Scalar(string path, string sql)
    {
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadOnly))
        using (var stmt = db.Prepare(sql)) { Equal(true, stmt.Read()); return stmt.Integer(0); }
    }

    private static void Execute(string path, string sql, params byte[][] values)
    {
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
        using (var stmt = db.Prepare(sql))
        {
            for (int i = 0; i < values.Length; i++) stmt.Bind(i + 1, values[i]);
            stmt.Execute();
        }
    }

    private sealed class Fixture
    {
        public readonly string Root, MemoryPath, HistoryPath;
        public readonly MemoryStore Memories;
        public readonly HistoryStore History;
        public Fixture(string root, string name)
        {
            Root = Path.Combine(root, name);
            MemoryPath = Path.Combine(Root, "memories.db");
            HistoryPath = Path.Combine(Root, "history.db");
            Memories = new MemoryStore(MemoryPath);
            History = new HistoryStore(HistoryPath);
        }
        public VectorIndex Open(string revision = "model@rev1") { return new VectorIndex(MemoryPath, HistoryPath, revision); }
    }
}
