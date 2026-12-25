using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Vega;

internal static class SearchWindowTests
{
    [STAThread]
    private static int Main(string[] args)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            KeepsDraftAndConfirmsNewModel(args[0], false);
            KeepsDraftAndConfirmsNewModel(args[0], true);
            Console.WriteLine("Search window: 2/2 passed.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }

    private static void KeepsDraftAndConfirmsNewModel(string scratch, bool clearFirst)
    {
        var store = new SettingsStore(Path.Combine(scratch, "settings.xml"));
        store.Save(new ChatSettings("Vega", "Breve", ChatProvider.Ollama, "", "chat", embeddingModel: "synthetic-a"));
        var sent = new List<string>();
        var search = new SearchWindow(store.Load, (model, text, token) => {
            sent.Add(model + ":" + text);
            return Task.FromResult(new[] { "resultado anterior" });
        });
        bool closed = false;
        search.Closed += delegate { closed = true; };
        try
        {
            search.Show();
            var query = Controls(search).OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Consulta de búsqueda");
            var results = Controls(search).OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Resultados de búsqueda");
            var submit = Controls(search).OfType<Button>().Single(b => b.IsDefault);
            WaitUntilReady(submit);
            query.Text = "primera consulta";
            Click(submit);
            WaitUntilReady(submit);
            Check(sent.SequenceEqual(new[] { "synthetic-a:primera consulta" }), "Initial search did not use the original model.");

            query.Text = "borrador";
            if (clearFirst)
            {
                SaveModel(search, store, "");
                Check(search.IsVisible && query.Text == "borrador" && results.Text == "resultado anterior",
                    "Clearing the model lost the open window, draft or results.");
                Click(submit);
                WaitUntilReady(submit);
                Check(sent.Count == 1 && query.Text == "borrador", "Disabled search sent or lost the draft.");
                Check(Controls(search).OfType<TextBlock>().Any(t => t.Text == "No hay un modelo de embeddings configurado.") &&
                    Controls(search).OfType<TextBlock>().Any(t => t.Text == "Elige un modelo de embeddings en «Configuración…»."),
                    "Disabled search did not disclose the missing model.");
            }

            string displayed = results.Text;
            SaveModel(search, store, "synthetic-b");
            Check(search.IsVisible && query.Text == "borrador" && results.Text == displayed,
                "Saving the new model lost the open window, draft or results.");
            Click(submit);
            WaitUntilReady(submit);
            Check(sent.Count == 1, "First submission after changing the model sent the draft without confirmation.");
            Check(query.Text == "borrador" && Controls(search).OfType<TextBlock>().Any(t =>
                t.Text == "Cambió la configuración de búsqueda. Revisa el aviso y vuelve a buscar."), "Model-change confirmation or draft missing.");
            Click(submit);
            WaitUntilReady(submit);
            Check(sent.SequenceEqual(new[] { "synthetic-a:primera consulta", "synthetic-b:borrador" }), "Confirmed draft did not use the newly saved model.");
        }
        finally { if (!closed) search.Close(); }
    }

    private static void SaveModel(SearchWindow search, SettingsStore store, string model)
    {
        var settings = (SettingsWindow)Activator.CreateInstance(typeof(SettingsWindow), BindingFlags.Instance | BindingFlags.NonPublic,
            null, new object[] { store, store.Load() }, null);
        settings.Saved += (previous, saved) => Program.ApplySearchSettings(search, previous, saved);
        ((TextBox)Controls(settings).OfType<Label>().Single(l => (string)l.Content == "Modelo de _embeddings en Ollama").Target).Text = model;
        Click(Controls(settings).OfType<Button>().Single(b => b.IsDefault));
        Check(store.Load().EmbeddingModel == model, "Settings save did not persist the new model.");
    }

    private static void Click(Button button) { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }

    private static void WaitUntilReady(Button button)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!button.IsEnabled && watch.ElapsedMilliseconds < 3000)
        {
            Dispatcher.CurrentDispatcher.Invoke(new Action(delegate { }), DispatcherPriority.ApplicationIdle);
            Thread.Sleep(1);
        }
        Check(button.IsEnabled, "Search window did not become ready.");
    }

    private static IEnumerable<DependencyObject> Controls(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var descendant in Controls(child)) yield return descendant;
    }

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
