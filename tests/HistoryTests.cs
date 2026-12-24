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
            + Run("thread read recovers a hot journal without a new save", delegate { Recover(root, false); })
            + Run("search pages by newest turn and survives deletion of the cursor", delegate { SearchPages(root); })
            + Run("search bounds pages and keeps both Unicode excerpts", delegate { SearchLimits(root); })
            + Run("unreadable search turns retain their IDs without blocking older results", delegate { SearchUnreadable(root); });
        Console.WriteLine("{0} passed, {1} failed", 12 - failed, failed);
        return failed == 0 ? 0 : 1;
    }

    private static void Absent(string root)
    {
        string directory = Path.Combine(root, "absent");
        var store = new HistoryStore(Path.Combine(directory, "history.sqlite3"));
        Guid id = Guid.NewGuid();
        Equal(0, store.ListThreads().Length);
        Equal(null, store.ReadThread(id));
        Equal(0, store.ReadSearchPage(null, 1).Length);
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
            Throws<IOException>(delegate { store.ReadSearchPage(null, 1); });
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

    private static void SearchPages(string root)
    {
        var store = new HistoryStore(Path.Combine(root, "search-pages.sqlite3"));
        Guid older = store.CreateThread(ChatProvider.Ollama, "one", "first question", "first answer");
        Guid removed = store.CreateThread(ChatProvider.Magnitude, "two", "second question", "second answer");
        Equal(true, store.AppendTurn(older, "third question", "third answer"));
        var first = store.ReadSearchPage(null, 2);
        Equal(2, first.Length);
        Equal("third question\nthird answer", first[0].Text);
        Equal("second question\nsecond answer", first[1].Text);
        Equal(true, first[0].Id > first[1].Id);
        Equal(1, store.ReadSearchPage(first[1].Id, 2).Length);

        Equal(true, store.DeleteThread(removed));
        Equal(true, store.AppendTurn(older, "new question", "new answer"));
        var next = store.ReadSearchPage(first[1].Id, 2);
        Equal(1, next.Length);
        Equal("first question\nfirst answer", next[0].Text);
        Equal(true, next[0].Id < first[1].Id);
        Equal(0, store.ReadSearchPage(next[0].Id, 2).Length);
        var refreshed = store.ReadSearchPage(null, 4);
        Equal(3, refreshed.Length);
        Equal("new question\nnew answer", refreshed[0].Text);
        Equal(first[0].Id, refreshed[1].Id);
        Equal(next[0].Id, refreshed[2].Id);
    }

    private static void SearchLimits(string root)
    {
        var store = new HistoryStore(Path.Combine(root, "search-limits.sqlite3"));
        Guid id = store.CreateThread(ChatProvider.Ollama, "one", "q", "a");
        for (int i = 0; i < 31; i++) Equal(true, store.AppendTurn(id, "q", "a"));
        string question = new string('q', 249);
        string answer = new string('a', 249);
        Equal(true, store.AppendTurn(id, question + "😀long question", answer + "😀long reply"));
        Equal(true, store.AppendTurn(id, "q", new string('a', 498) + "long reply"));
        Throws<ArgumentOutOfRangeException>(delegate { store.ReadSearchPage(null, 0); });
        Throws<ArgumentOutOfRangeException>(delegate { store.ReadSearchPage(null, -1); });

        var page = store.ReadSearchPage(null, int.MaxValue);
        Equal(32, page.Length);
        Equal("q\n" + new string('a', 498), page[0].Text);
        Equal(question + "\n" + answer, page[1].Text);
        Equal(2, store.ReadSearchPage(page[31].Id, 32).Length);
        Equal(34, store.ReadThread(id).Turns.Length);
    }

    private static void SearchUnreadable(string root)
    {
        string path = Path.Combine(root, "search-unreadable.sqlite3");
        var store = new HistoryStore(path);
        store.CreateThread(ChatProvider.Ollama, "one", "readable", "reply");
        Guid badAnswer = store.CreateThread(ChatProvider.Ollama, "one", "question", "damaged");
        Guid badQuestion = store.CreateThread(ChatProvider.Ollama, "one", "damaged", "reply");
        var original = store.ReadSearchPage(null, 3);
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
        {
            using (var update = db.Prepare("UPDATE turns SET answer = X'00' WHERE thread_id = ?1"))
            {
                update.Bind(1, badAnswer.ToByteArray());
                update.Execute();
            }
            using (var update = db.Prepare("UPDATE turns SET question = X'' WHERE thread_id = ?1"))
            {
                update.Bind(1, badQuestion.ToByteArray());
                update.Execute();
            }
        }

        var page = store.ReadSearchPage(null, 2);
        Equal(2, page.Length);
        Equal(original[0].Id, page[0].Id);
        Equal(original[1].Id, page[1].Id);
        Equal(null, page[0].Text);
        Equal(null, page[1].Text);
        var next = store.ReadSearchPage(page[1].Id, 2);
        Equal(1, next.Length);
        Equal(original[2].Id, next[0].Id);
        Equal("readable\nreply", next[0].Text);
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
