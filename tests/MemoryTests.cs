using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Vega;

internal static class MemoryTests
{
    [STAThread]
    private static int Main(string[] args)
    {
        string root = args[0];
        int failed = Run("absent store is not created by list, edit or delete", () => Absent(root))
            + Run("explicit memories survive reopening and edits; deletion is selective", () => RoundTrip(root))
            + Run("add and edit do not leave plaintext in SQLite files", () => PrivateText(root))
            + Run("500 UTF-16 units accepted; invalid input preserves records and capacity", () => TextLimit(root))
            + Run("32 memories accepted; extra adds are rejected without eviction", () => CountLimit(root))
            + Run("unreadable rows remain visible, cannot be edited and can be deleted", () => Unreadable(root))
            + Run("malformed IDs do not hide healthy memories", () => MalformedId(root))
            + Run("an inaccessible store reports failure without replacing data", () => Inaccessible(root))
            + Run("management displays healthy and damaged entries; invalid edit stays open", () => Management(root))
            + Run("comparison finds duplicates after formatting normalization", ComparisonDuplicates)
            + Run("comparison finds direct negations in either order", ComparisonNegations)
            + Run("comparison matches canonically equivalent accents", () =>
                ComparisonIs(MemoryMatch.Duplicate, "Prefiero cafés", "Prefiero cafe\u0301s"))
            + Run("comparison matches optional first-person pronouns", () =>
                ComparisonIs(MemoryMatch.Duplicate, "Yo prefiero el té", "Prefiero el té"))
            + Run("comparison matches direct negation of tengo", () =>
                ComparisonIs(MemoryMatch.PossibleContradiction, "Tengo alergia al polen", "No tengo alergia al polen"))
            + Run("comparison matches direct negation with optional first-person pronouns", () =>
                ComparisonIs(MemoryMatch.PossibleContradiction, "Prefiero el té", "Yo no prefiero el té"))
            + Run("comparison finds direct negation of an employment role with an article", ComparisonRoleWithArticle)
            + Run("comparison finds direct negation of electricista", () =>
                ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como electricista", "No trabajo como electricista"))
            + Run("comparison finds direct negation of cocinera", () =>
                ComparisonIs(MemoryMatch.PossibleContradiction, "Tengo un empleo como cocinera", "No tengo un empleo como cocinera"))
            + Run("comparison finds direct negation of médico de atención primaria", () =>
                ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como médico de atención primaria", "No trabajo como médico de atención primaria"))
            + Run("comparison finds direct negation of desarrollador de software", () =>
                ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como desarrollador de software", "No trabajo como desarrollador de software"))
            + Run("comparison finds direct negation with a modifier before the specialty", () =>
                ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como desarrollador sénior de software", "No trabajo como desarrollador sénior de software"))
            + Run("comparison preserves direct negation with a modifier after the specialty", () =>
                ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como desarrollador de software sénior", "No trabajo como desarrollador de software sénior"))
            + Run("comparison rejects a manner clause after trabajo como", () =>
                ComparisonIs(MemoryMatch.None, "Trabajo como mejor puedo", "No trabajo como mejor puedo"))
            + Run("comparison rejects manner clauses after an employment noun", () =>
                ComparisonIs(MemoryMatch.None, "Tengo trabajo como exige la ley", "No tengo trabajo como exige la ley"))
            + Run("comparison rejects a finite clause after tengo un empleo como", () =>
                ComparisonIs(MemoryMatch.None, "Tengo un empleo como tenía en Madrid", "No tengo un empleo como tenía en Madrid"))
            + Run("comparison rejects a personal comparison after trabajo como", () =>
                ComparisonIs(MemoryMatch.None, "Trabajo como tú", "No trabajo como tú"))
            + Run("comparison does not infer conflicts or discard meaningful text", ComparisonUnrelated)
            + Run("memory suggestions still require a single supported statement", SuggestionUnchanged)
            + Run("confirmed insert, replace and merge publish only the committed survivor", () => ConfirmedChanges(root))
            + Run("confirmed resolution rejects stale reviews and invalid selections without writing", () => RejectedConfirmations(root))
            + Run("confirmed insert respects validation and capacity; replace works at capacity", () => ConfirmedLimits(root))
            + Run("confirmed merge rolls back an update and earlier delete if a later delete fails", () => FailedMerge(root));
        failed += Run("edit excludes itself, rechecks a changed draft and rejects stale edits", () => ResolutionEdit(root))
            + Run("manual review exposes all groups and previews a selective merge", () => ResolutionReview(root));
        Console.WriteLine("{0} passed, {1} failed", 34 - failed, failed);
        return failed == 0 ? 0 : 1;
    }

    private static void ComparisonDuplicates()
    {
        ComparisonIs(MemoryMatch.Duplicate, " \tME GUSTA\r\nEL CAFÉ. ", "Me gusta el café");
        ComparisonIs(MemoryMatch.Duplicate, "No me gusta el café.", "no me gusta el CAFÉ");
    }

    private static void ComparisonNegations()
    {
        ComparisonIs(MemoryMatch.PossibleContradiction, "Me gusta el café", "No me gusta el café");
        ComparisonIs(MemoryMatch.PossibleContradiction, " ME GUSTAN LOS TÉS. ", "No\tme gustan los tés");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Yo prefiero el té", "Yo no prefiero el té");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como aprendiz", "No trabajo como aprendiz");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como médico de urgencias", "No trabajo como médico de urgencias");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como médico general", "No trabajo como médico general");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Trabajo como ingeniero", "No trabajo como ingeniero");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Tengo trabajo como traductor", "No tengo trabajo como traductor");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Tengo experiencia como docente", "No tengo experiencia como docente");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Mi gato se llama Nube", "Mi gato no se llama Nube");
    }

    private static void ComparisonRoleWithArticle()
    {
        ComparisonIs(MemoryMatch.PossibleContradiction, "Tengo un trabajo como traductor", "No tengo un trabajo como traductor");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Tengo un empleo como traductora", "No tengo un empleo como traductora");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Tengo un empleo como médico", "No tengo un empleo como médico");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Tengo un empleo como médico de urgencias", "No tengo un empleo como médico de urgencias");
        ComparisonIs(MemoryMatch.PossibleContradiction, "Yo tengo un empleo como traductora", "No tengo un empleo como traductora");
    }

    private static void ComparisonUnrelated()
    {
        ComparisonIs(MemoryMatch.None, "Me gusta el café", "Me gusta el cafe");
        ComparisonIs(MemoryMatch.None, "Me gusta el café", "No me gusta el cafe");
        ComparisonIs(MemoryMatch.None, "Prefiero el té", "Prefiero el café");
        ComparisonIs(MemoryMatch.None, "Prefiero el té", "No prefiero el café");
        ComparisonIs(MemoryMatch.None, "Yo quiero el té", "Quiero el té");
        ComparisonIs(MemoryMatch.None, "Tengo alergia al polen", "No tengo alergia al polvo");
        ComparisonIs(MemoryMatch.None, "Tengo alergia al polen y al polvo", "No tengo alergia al polen y al polvo");
        ComparisonIs(MemoryMatch.None, "Tengo trabajo como tú", "No tengo trabajo como tú");
        ComparisonIs(MemoryMatch.None, "Trabajo como cualquiera", "No trabajo como cualquiera");
        ComparisonIs(MemoryMatch.None, "Me gusta el café como lo preparas", "No me gusta el café como lo preparas");
        ComparisonIs(MemoryMatch.None, "Mi gato se llama Nube", "Mi gato se llama Bruma");
        ComparisonIs(MemoryMatch.None, "Me gusta el café", "No disfruto el café");
        ComparisonIs(MemoryMatch.None, "Me gusta el café?", "No me gusta el café?");
        ComparisonIs(MemoryMatch.None, "Me gusta el café y el té", "No me gusta el café y el té");
        ComparisonIs(MemoryMatch.None, "Me gusta el café mientras leo", "No me gusta el café mientras leo");
        ComparisonIs(MemoryMatch.None, "Me gusta el café. Prefiero el té", "No me gusta el café. Prefiero el té");
        ComparisonIs(MemoryMatch.None, "Me gusta el café...", "Me gusta el café");
        ComparisonIs(MemoryMatch.None, null, " ");
    }

    private static void SuggestionUnchanged()
    {
        Equal(true, MemoryCommand.IsSuggestion("Yo prefiero el té."));
        Equal(true, MemoryCommand.IsSuggestion("Trabajo como aprendiz"));
        Equal(true, MemoryCommand.IsSuggestion("Mi gato se llama Nube"));
        Equal(false, MemoryCommand.IsSuggestion("Me gusta el café"));
        Equal(false, MemoryCommand.IsSuggestion("Prefiero el té y el café"));
    }

    private static void ComparisonIs(MemoryMatch expected, string left, string right)
    {
        Equal(expected, MemoryComparison.Compare(left, right));
        Equal(expected, MemoryComparison.Compare(right, left));
    }

    private static void MalformedId(string root)
    {
        string path = Path.Combine(root, "bad-id.sqlite3");
        var store = new MemoryStore(path);
        Guid damaged = store.Add("Dañado");
        Guid healthy = store.Add("Conservar");
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
        {
            db.Execute("PRAGMA ignore_check_constraints = ON");
            using (var cmd = db.Prepare("UPDATE memories SET id = X'00' WHERE id = ?1"))
            {
                cmd.Bind(1, damaged.ToByteArray());
                cmd.Execute();
            }
        }
        var before = File.ReadAllBytes(path);
        Equal("Conservar", store.List().Single(x => x.Id == healthy).Text);
        var window = new MemoriesWindow(store);
        try
        {
            var list = Controls(window).OfType<ListBox>().Single();
            Equal(true, list.Items.OfType<ListBoxItem>().Any(x => object.Equals(x.Tag, healthy)));
        }
        finally { window.Close(); }
        Equal(true, before.SequenceEqual(File.ReadAllBytes(path)));
    }

    private static void Absent(string root)
    {
        string folder = Path.Combine(root, "absent");
        var store = new MemoryStore(Path.Combine(folder, "memories.sqlite3"));
        Guid missing = Guid.NewGuid();
        Equal(0, store.List().Length);
        Equal(false, store.Edit(missing, "No crear"));
        Equal(false, store.Delete(missing));
        Equal(false, Directory.Exists(folder));
    }

    private static void RoundTrip(string root)
    {
        string path = Path.Combine(root, "roundtrip.sqlite3");
        var store = new MemoryStore(path);
        string text = "¿Qué? ' ; --\nÑ 😀 ";
        Guid first = store.Add(text);
        Guid second = store.Add("Segundo");
        store = new MemoryStore(path);
        Equal(2, store.List().Length);
        Equal(text, store.List().Single(x => x.Id == first).Text);
        Equal(true, store.Edit(first, "Editado"));
        Equal("Editado", new MemoryStore(path).List().Single(x => x.Id == first).Text);
        Equal(true, store.Delete(first));
        Equal(false, store.Delete(first));
        Equal(false, store.Edit(first, "No recrear"));
        var kept = new MemoryStore(path).List().Single();
        Equal(second, kept.Id);
        Equal("Segundo", kept.Text);
    }

    private static void PrivateText(string root)
    {
        string folder = Path.Combine(root, "private");
        string path = Path.Combine(folder, "memories.sqlite3");
        var store = new MemoryStore(path);
        const string original = "Recuerdo sintético privado E80B71";
        const string edited = "Recuerdo sintético editado CE9825";
        Guid id = store.Add(original);
        Equal(true, store.Edit(id, edited));
        foreach (string file in Directory.GetFiles(folder))
        {
            var bytes = File.ReadAllBytes(file);
            foreach (string value in new[] { original, edited })
                foreach (var encoding in new[] { Encoding.UTF8, Encoding.Unicode })
                {
                    var needle = encoding.GetBytes(value);
                    for (int i = 0; i <= bytes.Length - needle.Length; i++)
                        if (bytes[i] == needle[0] && bytes.Skip(i).Take(needle.Length).SequenceEqual(needle))
                            throw new InvalidOperationException("Se encontró texto en claro en SQLite.");
                }
        }
        Equal(edited, new MemoryStore(path).List().Single().Text);
    }

    private static void TextLimit(string root)
    {
        var store = new MemoryStore(Path.Combine(root, "length.sqlite3"));
        string limit = new string('a', 498) + "😀";
        string tooLong = limit + "b";
        Guid id = store.Add(limit);
        Equal(limit, store.List().Single().Text);
        foreach (string bad in new[] { null, "", " \t\r\n", tooLong, "\uD800" })
        {
            Throws<ArgumentException>(() => store.Add(bad));
            Throws<ArgumentException>(() => store.Edit(id, bad));
            var unchanged = store.List().Single();
            Equal(id, unchanged.Id);
            Equal(limit, unchanged.Text);
        }
        string edited = "😀" + new string('b', 498);
        Equal(true, store.Edit(id, edited));
        Equal(edited, store.List().Single().Text);
    }

    private static void CountLimit(string root)
    {
        string path = Path.Combine(root, "limit.sqlite3");
        var store = new MemoryStore(path);
        var items = Enumerable.Range(1, 32).ToDictionary(n => store.Add("Recuerdo " + n), n => "Recuerdo " + n);
        Throws<InvalidOperationException>(() => new MemoryStore(path).Add("Uno de más"));
        var unchanged = store.List();
        Equal(32, unchanged.Length);
        foreach (var item in unchanged) Equal(items[item.Id], item.Text);
        Equal(true, store.Delete(unchanged[0].Id));
        Guid replacement = store.Add("Espacio recuperado");
        var after = store.List();
        Equal(32, after.Length);
        Equal("Espacio recuperado", after.Single(x => x.Id == replacement).Text);
    }

    private static void Unreadable(string root)
    {
        string path = Path.Combine(root, "damaged.sqlite3");
        var store = new MemoryStore(path);
        Guid unreadable = store.Add("Dañar solo este");
        Guid healthy = store.Add("Conservar");
        Damage(path, unreadable);
        var list = store.List();
        Equal(2, list.Length);
        Equal(false, list.Single(x => x.Id == unreadable).IsReadable);
        Equal(null, list.Single(x => x.Id == unreadable).Text);
        Equal(true, list.Single(x => x.Id == healthy).IsReadable);
        Equal("Conservar", list.Single(x => x.Id == healthy).Text);
        Throws<InvalidDataException>(() => store.Edit(unreadable, "No reemplazar"));
        Equal(false, new MemoryStore(path).List().Single(x => x.Id == unreadable).IsReadable);
        Equal(true, store.Edit(healthy, "Aún legible"));
        Equal(true, store.Delete(unreadable));
        var kept = store.List().Single();
        Equal(healthy, kept.Id);
        Equal("Aún legible", kept.Text);
    }

    private static void Inaccessible(string root)
    {
        string path = Path.Combine(root, "locked.sqlite3");
        var store = new MemoryStore(path);
        Guid id = store.Add("No perder");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Throws<IOException>(() => store.List());
            Throws<IOException>(() => store.Add("No agregar"));
            Throws<IOException>(() => store.Edit(id, "No editar"));
            Throws<IOException>(() => store.Delete(id));
        }
        var kept = new MemoryStore(path).List().Single();
        Equal(id, kept.Id);
        Equal("No perder", kept.Text);
    }

    private static void Management(string root)
    {
        string path = Path.Combine(root, "window.sqlite3");
        var store = new MemoryStore(path);
        var window = new MemoriesWindow(store);
        try
        {
            var controls = Controls(window).ToArray();
            Equal(1, controls.OfType<ListBox>().Count());
            var list = controls.OfType<ListBox>().Single();
            var editor = controls.OfType<TextBox>().Single();
            var status = controls.OfType<TextBlock>().Single(x => x.Text == "No hay recuerdos guardados.");
            Guid damaged = store.Add("Dañar en la lista");
            Guid healthy = store.Add("Conservar en la lista");
            Damage(path, damaged);
            window.RefreshMemories();
            Equal(2, list.Items.Count);
            var edit = controls.OfType<Button>().Single(x => (string)x.Content == "_Editar");
            var delete = controls.OfType<Button>().Single(x => (string)x.Content == "_Eliminar…");
            list.SelectedItem = list.Items.Cast<ListBoxItem>().Single(x => (Guid)x.Tag == damaged);
            Equal(true, delete.IsEnabled);
            Equal(false, edit.IsEnabled);
            Equal("No se pudo leer este recuerdo. Puedes eliminarlo.", status.Text);
            list.SelectedItem = list.Items.Cast<ListBoxItem>().Single(x => (Guid)x.Tag == healthy);
            Equal("Conservar en la lista", editor.Text);
            Equal(true, editor.IsReadOnly);
            Equal(true, edit.IsEnabled);
            edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal(false, editor.IsReadOnly);
            string invalid = new string('a', 501);
            editor.Text = invalid;
            edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("El recuerdo no puede superar 500 unidades UTF-16.", status.Text);
            Equal(false, editor.IsReadOnly);
            Equal(invalid, editor.Text);
            Equal("Conservar en la lista", store.List().Single(x => x.Id == healthy).Text);
            editor.Text = "Cambio local";
            edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Equal("Recuerdo guardado.", status.Text);
            Equal(true, editor.IsReadOnly);
            Equal("Cambio local", store.List().Single(x => x.Id == healthy).Text);
            Equal(2, list.Items.Count);
        }
        finally { window.Close(); }
    }

    private static void ResolutionEdit(string root)
    {
        var store = new MemoryStore(Path.Combine(root, "review-edit.sqlite3"));
        Guid edited = store.Add("Texto inicial");
        store.Add("No me gusta el café");
        store.Add("Prefiero el té");
        var window = new MemoriesWindow(store);
        var list = Controls(window).OfType<ListBox>().Single();
        var editor = Controls(window).OfType<TextBox>().Single();
        window.Show();
        try
        {
            list.SelectedIndex = 0;
            ResolutionTest.Click(window, "_Editar");
            var status = Controls(window).OfType<TextBlock>().Single(x => x.IsVisible &&
                x.Text == "Edita el texto y elige «Guardar» para aplicar el cambio.");
            var before = store.List();
            long revision = MemoryStore.Revision;
            ResolutionTest.Click(window, "_Guardar");
            Equal("Recuerdo guardado.", status.Text);
            EqualMemories(store, before);
            Equal(revision, MemoryStore.Revision);
            Equal(true, editor.IsReadOnly);

            ResolutionTest.Click(window, "_Editar");
            editor.Text = "Me gusta el café";
            ResolutionTest.During(() => ResolutionTest.Click(window, "_Guardar"),
                dialog => ResolutionTest.Click(dialog, "_Cancelar"));
            Equal(false, editor.IsReadOnly);
            Equal("Me gusta el café", editor.Text);
            EqualMemories(store, before);
            Equal(revision, MemoryStore.Revision);
            ResolutionTest.During(() => ResolutionTest.Click(window, "_Guardar"), dialog =>
            {
                Equal(1, Controls(dialog).OfType<CheckBox>().Count());
                Controls(dialog).OfType<CheckBox>().Single().IsChecked = true;
                Controls(dialog).OfType<TextBox>().Single().Text = "Prefiero el té.";
                ResolutionTest.Click(dialog, "_Ver resultado");
                Equal(2, Controls(dialog).OfType<CheckBox>().Count());
                ResolutionTest.Click(dialog, "_Ver resultado");
                ResolutionTest.HasText(dialog, "Se conservará sin cambios (Duplicado):\nPrefiero el té");
                EqualMemories(store, before);
                Equal(revision, MemoryStore.Revision);
                store.Edit(edited, "Cambio concurrente");
                ResolutionTest.Click(dialog, "_Confirmar");
            });
            EqualMemories(store, new PersonalMemory(edited, "Cambio concurrente"), before[1], before[2]);
            Equal(revision + 1, MemoryStore.Revision);
            ResolutionTest.HasText(window, "Los recuerdos han cambiado. Vuelve a revisar la lista antes de confirmar.");

            ResolutionTest.Click(window, "_Editar");
            editor.Text = "Otra edición";
            store.Edit(edited, "Cambio antes de revisar");
            ResolutionTest.Click(window, "_Guardar");
            EqualMemories(store, new PersonalMemory(edited, "Cambio antes de revisar"), before[1], before[2]);
            Equal(revision + 2, MemoryStore.Revision);
            ResolutionTest.HasText(window, "Los recuerdos han cambiado. Vuelve a revisar la lista antes de confirmar.");
        }
        finally { window.Close(); }
    }

    private static void ResolutionReview(string root)
    {
        var store = new MemoryStore(Path.Combine(root, "review-manual.sqlite3"));
        Guid survivor = store.Add("Me gusta el café");
        store.Add("Me gusta el café.");
        store.Add("No me gusta el café");
        store.Add("Prefiero el té");
        store.Add("Prefiero el té.");
        var window = new MemoriesWindow(store);
        window.Show();
        try
        {
            var before = store.List();
            long revision = MemoryStore.Revision;
            ResolutionTest.During(() => ResolutionTest.Click(window, "_Revisar…"), dialog =>
            {
                var anchors = Controls(dialog).OfType<ComboBox>().Single();
                Equal(5, anchors.Items.Count);
                anchors.SelectedIndex = 3;
                dialog.UpdateLayout();
                ResolutionTest.HasText(dialog, "Duplicado: Prefiero el té.");
                Equal(1, Controls(dialog).OfType<CheckBox>().Count());
                anchors.SelectedIndex = 0;
                foreach (var check in Controls(dialog).OfType<CheckBox>()) check.IsChecked = true;
                Controls(dialog).OfType<TextBox>().Single().Text = "Prefiero descafeinado";
                ResolutionTest.Click(dialog, "_Ver resultado");
                ResolutionTest.HasText(dialog, "Resultado:\nPrefiero descafeinado");
                ResolutionTest.HasText(dialog, "Se eliminará:\nMe gusta el café.");
                ResolutionTest.HasText(dialog, "Se eliminará:\nNo me gusta el café");
                EqualMemories(store, before);
                Equal(revision, MemoryStore.Revision);
                ResolutionTest.Click(dialog, "_Confirmar");
            });
            EqualMemories(store, new PersonalMemory(survivor, "Prefiero descafeinado"), before[3], before[4]);
            Equal(revision + 1, MemoryStore.Revision);
        }
        finally { window.Close(); }
    }

    private static void ConfirmedChanges(string root)
    {
        var store = new MemoryStore(Path.Combine(root, "confirmed.sqlite3"));
        Guid saved = Guid.Empty;
        PersonalMemory[] published = null;
        int notifications = 0;
        long revision = MemoryStore.Revision;
        Action<string, Guid> onSaved = (path, id) =>
        {
            Equal(store.DatabasePath, path);
            Equal(revision + notifications + 1, MemoryStore.Revision);
            published = new MemoryStore(path).List();
            saved = id;
            notifications++;
        };
        MemoryStore.MemorySaved += onSaved;
        try
        {
            Guid first = store.ApplyConfirmedResolution(store.List(), new Guid[0], "Primero");
            Equal(first, saved);
            EqualMemories(store, new PersonalMemory(first, "Primero"));
            Guid second = store.ApplyConfirmedResolution(store.List(), new Guid[0], "Segundo");
            Equal(second, saved);
            EqualMemories(store, new PersonalMemory(first, "Primero"), new PersonalMemory(second, "Segundo"));
            Equal(first, store.ApplyConfirmedResolution(store.List(), new[] { first }, "Editado"));
            Equal(first, saved);
            EqualMemories(store, new PersonalMemory(first, "Editado"), new PersonalMemory(second, "Segundo"));
            Guid kept = store.Add("Sin seleccionar");
            Guid damaged = store.Add("Dañar");
            Damage(store.DatabasePath, damaged);
            Equal(second, store.ApplyConfirmedResolution(store.List(), new[] { second, first }, "Combinado"));
            Equal(second, saved);
            var expected = new[] { new PersonalMemory(second, "Combinado"), new PersonalMemory(kept, "Sin seleccionar"),
                new PersonalMemory(damaged, null) };
            EqualMemories(published, expected);
            EqualMemories(store, expected);
            Equal(6, notifications);
            Equal(revision + 6, MemoryStore.Revision);
        }
        finally { MemoryStore.MemorySaved -= onSaved; }
    }

    private static void RejectedConfirmations(string root)
    {
        var store = new MemoryStore(Path.Combine(root, "rejected.sqlite3"));
        Guid first = store.Add("Primero");
        Guid second = store.Add("Segundo");
        var reviewed = store.List();
        store.Edit(second, "Cambio sin revisar");
        RejectConfirmation<InvalidOperationException>(store, reviewed, new[] { first }, "No editar");
        reviewed = store.List();
        Guid third = store.Add("Nuevo sin revisar");
        RejectConfirmation<InvalidOperationException>(store, reviewed, new Guid[0], "No añadir");
        reviewed = store.List();
        store.Delete(third);
        RejectConfirmation<InvalidOperationException>(store, reviewed, new[] { first, third }, "No fusionar");
        reviewed = store.List();
        Damage(store.DatabasePath, second);
        RejectConfirmation<InvalidOperationException>(store, reviewed, new[] { first }, "No editar");
        reviewed = store.List();
        RejectConfirmation<ArgumentException>(store, reviewed, new[] { first, first }, "No duplicar selección");
        RejectConfirmation<ArgumentException>(store, reviewed, new[] { first, third }, "No fusionar");
        RejectConfirmation<InvalidDataException>(store, reviewed, new[] { first, second }, "No sobrescribir");
    }

    private static void ConfirmedLimits(string root)
    {
        var store = new MemoryStore(Path.Combine(root, "confirmed-limit.sqlite3"));
        for (int i = 0; i < MemoryStore.MaxItems; i++) store.Add("Recuerdo " + i);
        var reviewed = store.List();
        var first = reviewed[0].Id;
        RejectConfirmation<InvalidOperationException>(store, reviewed, new Guid[0], "No añadir");
        string limit = new string('a', 498) + "😀";
        foreach (var bad in new[] { null, "", " \t\r\n", limit + "b", "\uD800" })
            RejectConfirmation<ArgumentException>(store, reviewed, new[] { first }, bad);
        Equal(first, store.ApplyConfirmedResolution(reviewed, new[] { first }, limit));
        reviewed[0] = new PersonalMemory(first, limit);
        EqualMemories(store, reviewed);
    }

    private static void FailedMerge(string root)
    {
        var store = new MemoryStore(Path.Combine(root, "failed-merge.sqlite3"));
        Guid first = store.Add("Primero");
        Guid second = store.Add("Segundo");
        Guid third = store.Add("Tercero");
        string thirdKey = BitConverter.ToString(third.ToByteArray()).Replace("-", "");
        using (var db = new HistoryDatabase(store.DatabasePath, HistoryDatabase.Access.ReadWrite))
            db.Execute("CREATE TRIGGER reject_third BEFORE DELETE ON memories WHEN OLD.id = X'" + thirdKey +
                "' BEGIN SELECT RAISE(ABORT, 'synthetic failure'); END");
        RejectConfirmation<IOException>(store, store.List(), new[] { first, second, third }, "No guardar a medias");
    }

    private static void RejectConfirmation<T>(MemoryStore store, PersonalMemory[] reviewed, Guid[] selected, string text)
        where T : Exception
    {
        var before = store.List();
        long revision = MemoryStore.Revision;
        int notifications = 0;
        Action<string, Guid> onSaved = (path, id) => notifications++;
        MemoryStore.MemorySaved += onSaved;
        try { Throws<T>(() => store.ApplyConfirmedResolution(reviewed, selected, text)); }
        finally { MemoryStore.MemorySaved -= onSaved; }
        EqualMemories(store, before);
        Equal(revision, MemoryStore.Revision);
        Equal(0, notifications);
    }

    private static void EqualMemories(MemoryStore store, params PersonalMemory[] expected)
    {
        EqualMemories(new MemoryStore(store.DatabasePath).List(), expected);
    }

    private static void EqualMemories(PersonalMemory[] actual, PersonalMemory[] expected)
    {
        Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Equal(expected[i].Id, actual[i].Id);
            Equal(expected[i].Text, actual[i].Text);
        }
    }

    private static void Damage(string path, Guid id)
    {
        // Inject a single invalid DPAPI payload; observe the outcome via store/window APIs.
        using (var db = new HistoryDatabase(path, HistoryDatabase.Access.ReadWrite))
        using (var write = db.Prepare("UPDATE memories SET text = X'010203' WHERE id = ?1"))
        {
            write.Bind(1, id.ToByteArray());
            write.Execute();
        }
    }

    private static IEnumerable<DependencyObject> Controls(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var nested in Controls(child)) yield return nested;
    }

    private static int Run(string name, Action test)
    {
        try { test(); Console.WriteLine("PASS: " + name); return 0; }
        catch (Exception error) { Console.Error.WriteLine("FAIL: {0}: {1}", name, error); return 1; }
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
