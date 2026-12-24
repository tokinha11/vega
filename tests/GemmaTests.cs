using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using Vega;

internal static class GemmaTests
{
    private static int passed;

    private static int Main()
    {
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Run();
            Console.WriteLine("Passed: {0}", passed);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void Run()
    {
        string query = "¿En qué lenguaje prefiere ver los ejemplos de programación?";
        using (var process = Process.GetCurrentProcess())
        {
            long baseline = Memory(process, "baseline");
            var watch = Stopwatch.StartNew();
            using (var encoder = new GemmaEncoder())
            {
                double load = watch.Elapsed.TotalMilliseconds;
                float[] question = encoder.Encode(query, true, CancellationToken.None);
                Console.WriteLine("Load: {0:F1} ms; first encode: {1:F1} ms", load, watch.Elapsed.TotalMilliseconds - load);
                CheckVector(question);
                Warm(encoder, query, question);
                string longQuery = String.Empty;
                while (longQuery.Length < 500) longQuery += query + " ";
                longQuery = longQuery.Substring(0, 500);
                Warm(encoder, longQuery, Encode(encoder, longQuery, true));
                long loaded = Memory(process, "loaded");
                Console.WriteLine("Private memory increase: {0:F1} MiB", MiB(loaded - baseline));
                Pass("unit 768-vectors and repeatability");

                Require(!String.Equals(Path.GetFullPath(Environment.CurrentDirectory).TrimEnd('\\'),
                    AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase),
                    "Run from a different directory than bin to verify base-directory loading");
                ModuleInBase(process, "onnxruntime.dll");
                ModuleInBase(process, "hf_tokenizers.dll");
                Pass("local native libraries loaded into this process");

                Compare(encoder, question, "Prefiero que los ejemplos de código estén escritos en C#.",
                    "El tren a Valencia sale a las ocho de la mañana.");
                Compare(encoder, Encode(encoder, "¿Qué bebida toma por las mañanas?", true),
                    "Cada mañana desayuno con una taza de café.", "Estoy leyendo una novela de misterio.");
                Require(Dot(question, Encode(encoder, query, false)) < 0.999, "Query and document prompts gave the same vector");
                Pass("synthetic Spanish retrieval and distinct prompts");

                using (var cancellation = new CancellationTokenSource())
                {
                    cancellation.Cancel();
                    Expect<OperationCanceledException>(() => encoder.Encode(query, true, cancellation.Token));
                }
                Pass("pre-cancelled encode");
                encoder.Dispose();
                Expect<ObjectDisposedException>(() => encoder.Encode(query, true, CancellationToken.None));
                Pass("idempotent disposal and disposed API");
            }
            Memory(process, "disposed");
        }
    }

    private static void Warm(GemmaEncoder encoder, string query, float[] expected)
    {
        var elapsed = new double[12];
        var watch = new Stopwatch();
        for (int i = 0; i < elapsed.Length; i++)
        {
            watch.Restart();
            float[] repeated = encoder.Encode(query, true, CancellationToken.None);
            elapsed[i] = watch.Elapsed.TotalMilliseconds;
            CheckVector(repeated);
            Require(Dot(expected, repeated) > 0.99999, "Repeated query changed");
        }
        Array.Sort(elapsed);
        Console.WriteLine("Warm encode ({0} UTF-16 units): median {1:F1} ms, max {2:F1} ms (n={3})",
            query.Length, (elapsed[5] + elapsed[6]) / 2, elapsed[11], elapsed.Length);
    }

    private static void ModuleInBase(Process process, string name)
    {
        string expected = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
        foreach (ProcessModule module in process.Modules)
        {
            if (String.Equals(expected, module.FileName, StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("In-process native module: {0}", expected);
                return;
            }
        }
        throw new FileNotFoundException("Expected in-process native module", expected);
    }

    private static void Compare(GemmaEncoder encoder, float[] query, string relevant, string unrelated)
    {
        double positive = Dot(query, Encode(encoder, relevant, false));
        double negative = Dot(query, Encode(encoder, unrelated, false));
        Console.WriteLine("Spanish cosine: relevant={0:F4}, unrelated={1:F4}", positive, negative);
        Require(positive > negative + 0.05, "Spanish relevant result did not rank above unrelated result");
    }

    private static float[] Encode(GemmaEncoder encoder, string text, bool query)
    {
        float[] vector = encoder.Encode(text, query, CancellationToken.None);
        CheckVector(vector);
        return vector;
    }

    private static void CheckVector(float[] vector)
    {
        Require(vector.Length == 768 && Math.Abs(Dot(vector, vector) - 1) < 0.00001,
            "Expected finite, unit-length 768-vector");
    }

    private static double Dot(float[] left, float[] right)
    {
        double sum = 0;
        for (int i = 0; i < left.Length; i++) sum += (double)left[i] * right[i];
        return sum;
    }

    private static long Memory(Process process, string label)
    {
        process.Refresh();
        Console.WriteLine("{0}: working set {1:F1} MiB, peak working set {2:F1} MiB, private {3:F1} MiB",
            label, MiB(process.WorkingSet64), MiB(process.PeakWorkingSet64), MiB(process.PrivateMemorySize64));
        return process.PrivateMemorySize64;
    }

    private static double MiB(long bytes) { return bytes / 1048576d; }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Pass(string name)
    {
        passed++;
        Console.WriteLine("PASS: " + name);
    }
}
