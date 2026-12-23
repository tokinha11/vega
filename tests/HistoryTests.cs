using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Vega;

internal static class HistoryTests
{
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--spill")
        {
            LeaveHotJournal(args[1]);
            return 1;
        }

        string root = args[0];
        int failed = Run("missing history stays absent", delegate { Absent(root); })
            + Run("reopen, activity order, complete pairs and no pruning", delegate { RoundTrip(root); })
            + Run("private fields never appear as plaintext on disk", delegate { PrivateFields(root); })
            + Run("deletion affects one thread and stale append cannot recreate it", delegate { Delete(root); })
            + Run("failure is reported and leaves stored history unchanged", delegate { Failure(root); })
            + Run("unreadable preview leaves both threads listed and permits selective deletion", delegate { UnreadablePreview(root, false); })
            + Run("empty preview blob leaves both threads listed and permits selective deletion", delegate { UnreadablePreview(root, true); })
            + Run("list recovers a hot journal without a new save", delegate { Recover(root, true); })
            + Run("thread read recovers a hot journal without a new save", delegate { Recover(root, false); });
        Console.WriteLine("{0} passed, {1} failed", 9 - failed, failed);
        return failed == 0 ? 0 : 1;
    }

    private static void Absent(string root)
    {
        string directory = Path.Combine(root, "absent");
        var store = new HistoryStore(Path.Combine(directory, "history.sqlite3"));
        Guid id = Guid.NewGuid();
        Equal(0, store.ListThreads().Length);
        Equal(null, store.ReadThread(id));
        Equal(false, store.AppendTurn(id, "question", "answer"));
        Equal(false, store.DeleteThread(id));
        Equal(false, Directory.Exists(directory));
    }

    private static void RoundTrip(string root)
    {
        string path = Path.Combine(root, "reopen", "history.sqlite3");
        var store = new HistoryStore(path);
        string first = "¿Quién? ' \" ; --\0 A😀";
        string answer = new string('ñ', 17000);
        DateTime before = DateTime.UtcNow;
        Guid id = store.CreateThread(ChatProvider.Ollama, "equipo/modelo:2", first, answer);
        Guid other = store.CreateThread(ChatProvider.Magnitude, "otro", "second thread", "second answer");
        Equal(other, store.ListThreads()[0].Id);
        for (int i = 1; i <= 10; i++)
            Equal(true, store.AppendTurn(id, "question " + i, "answer " + i));
        DateTime after = DateTime.UtcNow;

        store = new HistoryStore(path);
        var list = store.ListThreads();
        Equal(2, list.Length);
        Equal(id, list[0].Id);
        Equal(first, list[0].FirstQuestion);
        Equal(DateTimeKind.Utc, list[0].UpdatedUtc.Kind);
        Equal(true, list[0].UpdatedUtc >= before && list[0].UpdatedUtc <= after);
        Equal(other, list[1].Id);
        Equal("second thread", list[1].FirstQuestion);
        var thread = store.ReadThread(id);
        Equal(ChatProvider.Ollama, thread.Provider);
        Equal("equipo/modelo:2", thread.ModelId);
        Equal(11, thread.Turns.Length);
        Equal(Tuple.Create(first, answer), thread.Turns[0]);
        for (int i = 1; i <= 10; i++)
            Equal(Tuple.Create("question " + i, "answer " + i), thread.Turns[i]);
        Equal(ChatProvider.Magnitude, store.ReadThread(other).Provider);
    }

    private static void PrivateFields(string root)
    {
        string directory = Path.Combine(root, "private");
        string path = Path.Combine(directory, "history.sqlite3");
        var store = new HistoryStore(path);
        const string model = "Private-Model-2318";
        const string first = "Private first question-239187";
        const string answer = "Private first answer-685491";
        const string followup = "Private followup-193003";
        const string reply = "Private second answer-284754";
        Guid id = store.CreateThread(ChatProvider.Magnitude, model, first, answer);
        Equal(true, store.AppendTurn(id, followup, reply));
        Equal(true, File.Exists(path));
        foreach (var file in Directory.GetFiles(directory))
        {
            byte[] data = File.ReadAllBytes(file);
            foreach (var value in new[] { "Magnitude", model, first, answer, followup, reply })
            {
                NotPresent(data, Encoding.UTF8.GetBytes(value));
                NotPresent(data, Encoding.Unicode.GetBytes(value));
            }
        }
        var reopened = new HistoryStore(path);
        Equal(first, reopened.ListThreads()[0].FirstQuestion);
        Equal(Tuple.Create(followup, reply), reopened.ReadThread(id).Turns[1]);
    }

    private static void Delete(string root)
    {
        string path = Path.Combine(root, "delete.sqlite3");
        var stale = new HistoryStore(path);
        var store = new HistoryStore(path);
        Guid removed = stale.CreateThread(ChatProvider.Magnitude, "one", "remove", "remove answer");
        Equal(true, stale.AppendTurn(removed, "also remove", "also remove answer"));
        Guid kept = store.CreateThread(ChatProvider.Ollama, "two", "keep", "keep answer");
        Equal(true, store.DeleteThread(removed));
        Equal(false, stale.AppendTurn(removed, "stale question", "stale answer"));
        Equal(false, stale.DeleteThread(removed));
        store = new HistoryStore(path);
        Equal(null, store.ReadThread(removed));
        var list = store.ListThreads();
        Equal(1, list.Length);
        Equal(kept, list[0].Id);
        Equal("keep", list[0].FirstQuestion);
        var thread = store.ReadThread(kept);
        Equal(ChatProvider.Ollama, thread.Provider);
        Equal("two", thread.ModelId);
        Equal(1, thread.Turns.Length);
        Equal(Tuple.Create("keep", "keep answer"), thread.Turns[0]);
    }

    private static void Failure(string root)
    {
        string path = Path.Combine(root, "failure.sqlite3");
        var store = new HistoryStore(path);
        Guid id = store.CreateThread(ChatProvider.Magnitude, "one", "keep", "keep answer");
        var original = store.ListThreads()[0];
        Throws<ArgumentNullException>(delegate { store.AppendTurn(id, "partial", null); });
        Throws<ArgumentNullException>(delegate { store.CreateThread(ChatProvider.Ollama, "two", "partial", null); });
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Throws<IOException>(delegate { store.ListThreads(); });
            Throws<IOException>(delegate { store.AppendTurn(id, "blocked", "blocked answer"); });
        }
        store = new HistoryStore(path);
        var list = store.ListThreads();
        Equal(1, list.Length);
        Equal(id, list[0].Id);
        Equal("keep", list[0].FirstQuestion);
        Equal(original.UpdatedUtc, list[0].UpdatedUtc);
        var thread = store.ReadThread(id);
        Equal(1, thread.Turns.Length);
        Equal(Tuple.Create("keep", "keep answer"), thread.Turns[0]);
    }

    private static void UnreadablePreview(string root, bool empty)
    {
        string path = Path.Combine(root, empty ? "empty-preview.sqlite3" : "unreadable-preview.sqlite3");
        var store = new HistoryStore(path);
        Guid kept = store.CreateThread(ChatProvider.Ollama, "two", "keep", "keep answer");
        Guid unreadable = store.CreateThread(ChatProvider.Magnitude, "one", "unreadable", "answer");
        DateTime updated = store.ListThreads()[0].UpdatedUtc;
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
        using (var update = db.Prepare(empty ? "UPDATE turns SET question = X'' WHERE thread_id = ?1"
            : "UPDATE turns SET question = X'00' WHERE thread_id = ?1"))
        {
            update.Bind(1, unreadable.ToByteArray());
            update.Execute();
        }

        var list = store.ListThreads();
        Equal(2, list.Length);
        Equal(unreadable, list[0].Id);
        Equal(updated, list[0].UpdatedUtc);
        Equal(null, list[0].FirstQuestion);
        Equal(kept, list[1].Id);
        Equal("keep", list[1].FirstQuestion);
        Equal(Tuple.Create("keep", "keep answer"), store.ReadThread(kept).Turns[0]);
        if (empty) Throws<IOException>(delegate { store.ReadThread(unreadable); });
        else Throws<CryptographicException>(delegate { store.ReadThread(unreadable); });
        Equal(unreadable, store.ListThreads()[0].Id);
        Equal(true, store.DeleteThread(unreadable));
        Equal(null, store.ReadThread(unreadable));
        Equal(kept, store.ListThreads()[0].Id);
        Equal(1, store.ListThreads().Length);
        Equal(Tuple.Create("keep", "keep answer"), store.ReadThread(kept).Turns[0]);
    }

    private static void Recover(string root, bool listFirst)
    {
        string path = Path.Combine(root, listFirst ? "recover-list.sqlite3" : "recover-thread.sqlite3");
        var store = new HistoryStore(path);
        Guid id = store.CreateThread(ChatProvider.Ollama, "owner", "committed question", "committed answer");
        var before = store.ListThreads()[0];
        var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--spill \"" + path + "\"");
        start.UseShellExecute = false;
        using (var child = Process.Start(start))
        {
            child.WaitForExit();
            Equal(0, child.ExitCode);
        }

        string journal = path + "-journal";
        // A synced rollback header distinguishes a hot journal from a merely created journal.
        Equal("D9-D5-05-F9-20-A1-63-D7", BitConverter.ToString(File.ReadAllBytes(journal), 0, 8));
        store = new HistoryStore(path);
        if (listFirst)
        {
            var list = store.ListThreads();
            Equal(1, list.Length);
            Equal(id, list[0].Id);
            Equal(before.UpdatedUtc, list[0].UpdatedUtc);
            Equal("committed question", list[0].FirstQuestion);
            Equal(false, File.Exists(journal));
        }
        var thread = store.ReadThread(id);
        Equal(ChatProvider.Ollama, thread.Provider);
        Equal("owner", thread.ModelId);
        Equal(1, thread.Turns.Length);
        Equal(Tuple.Create("committed question", "committed answer"), thread.Turns[0]);
        Equal(false, File.Exists(journal));
    }

    private static void LeaveHotJournal(string path)
    {
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
        {
            db.Execute("PRAGMA cache_size = 1");
            db.Execute("BEGIN IMMEDIATE");
            db.Execute("UPDATE turns SET question = zeroblob(131072), answer = zeroblob(131072)");
            // Exit the child without unwinding the connection or committing its spilled changes.
            Environment.Exit(0);
        }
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
            Console.Error.WriteLine("FAIL: {0}: {1}", name, error);
            return 1;
        }
    }

    private static void NotPresent(byte[] data, byte[] needle)
    {
        for (int i = 0; i <= data.Length - needle.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && data[i + j] == needle[j]) j++;
            if (j == needle.Length) throw new InvalidOperationException("Found plaintext in the history files.");
        }
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!object.Equals(expected, actual))
            throw new InvalidOperationException(string.Format("Expected [{0}], got [{1}].", expected, actual));
    }
}
