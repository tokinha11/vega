using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

#if WHISPER_CHILD
internal static class WhisperChild
{
    private static int Main(string[] args)
    {
        if (string.Join(" ", args) != "-m ggml-base.bin -f - -l auto -ng -np -nt -of vega") return 20;
        if (!File.Exists("ggml-base.bin") || Environment.GetEnvironmentVariable("GGML_BACKEND_PATH") != null ||
            !string.Equals(Environment.GetEnvironmentVariable("PATH"), Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase)) return 21;
        string mode = File.ReadAllText("ggml-base.bin");
        if (mode == "hang")
        {
            File.WriteAllText("child.pid", Process.GetCurrentProcess().Id.ToString());
            Thread.Sleep(15000); // Never reads stdin; also tests cancellation of a blocked writer.
            return 22;
        }
        using (var wav = new BinaryReader(Console.OpenStandardInput()))
        {
            if (new string(wav.ReadChars(4)) != "RIFF" || wav.ReadUInt32() != 40 ||
                new string(wav.ReadChars(8)) != "WAVEfmt " || wav.ReadUInt32() != 16 ||
                wav.ReadUInt16() != 1 || wav.ReadUInt16() != 1 || wav.ReadUInt32() != 16000 ||
                wav.ReadUInt32() != 32000 || wav.ReadUInt16() != 2 || wav.ReadUInt16() != 16 ||
                new string(wav.ReadChars(4)) != "data" || wav.ReadUInt32() != 4 ||
                wav.ReadInt16() != -32768 || wav.ReadInt16() != 0x1a0d || wav.BaseStream.ReadByte() != -1) return 23;
        }
        if (mode == "fail" || mode == "decode")
        {
            Console.Error.WriteLine(mode == "decode" ? "error: failed to read audio file '-'" : "private diagnostic");
            Console.Write("partial transcript");
            return mode == "fail" ? 10 : 0;
        }
        if (mode == "stderr" || mode == "stdout")
        {
            var output = mode == "stderr" ? Console.OpenStandardError() : Console.OpenStandardOutput();
            var block = Enumerable.Repeat((byte)'z', 4096).ToArray();
            for (int i = 0; i < 128; i++) output.Write(block, 0, block.Length);
            Thread.Sleep(15000);
            return 24;
        }
        Console.Error.WriteLine("read_audio_data: read 48 bytes from stdin");
        string text = mode == "empty" ? "\r\n\t " : "\r\n ¡Hola, qué tal! Hello. \r\n";
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        Console.OpenStandardOutput().Write(bytes, 0, bytes.Length);
        return 0;
    }
}
#else
namespace Vega
{
    internal static class WhisperTests
    {
        private static readonly byte[] Audio = { 0x00, 0x80, 0x0d, 0x1a };
        private const string Setup = "No se pudo iniciar Whisper. Ejecuta setup-dictation.cmd.";
        private const string Failed = "No se pudo transcribir el audio con Whisper.";
        private const string Overflow = "Whisper produjo demasiados datos.";
        private const string TimedOut = "Whisper tardó demasiado en transcribir el audio.";
        private const string InvalidAudio = "Se requiere audio PCM de 16 bits, mono, a 16 kHz, de hasta 120 segundos.";
        private static int failures;

        [DllImport("kernel32.dll")] private static extern bool FreeConsole();
        [DllImport("kernel32.dll")] private static extern bool AllocConsole();
        [DllImport("kernel32.dll")] private static extern bool SetConsoleCP(uint codePage);

        private static int Main(string[] args)
        {
            if (args.Length == 2)
            {
                // Change only a private console, not the caller's console or machine settings.
                if (!FreeConsole() || !AllocConsole() || !SetConsoleCP(65001) ||
                    Console.InputEncoding.CodePage != 65001 || Console.InputEncoding.GetPreamble().Length != 3) return 30;
                string utf8 = Directory.CreateDirectory(Path.Combine(args[0], "utf8")).FullName;
                File.Copy(Path.Combine(args[0], "whisper-cli.exe"), Path.Combine(utf8, "whisper-cli.exe"));
                File.WriteAllText(Path.Combine(utf8, "ggml-base.bin"), "success");
                var transcriber = new WhisperTranscriber(utf8, TimeSpan.FromSeconds(5));
                try
                {
                    return transcriber.TranscribeAsync(Audio, CancellationToken.None).GetAwaiter().GetResult() ==
                        "¡Hola, qué tal! Hello." ? 0 : 31;
                }
                catch (InvalidOperationException error) { return error.Message == Failed ? 32 : 33; }
            }
            string root = Path.Combine(args[0], "runtime con espacios y acento á");
            Directory.CreateDirectory(root);
            string exe = Path.Combine(root, "whisper-cli.exe"), model = Path.Combine(root, "ggml-base.bin");
            string pidFile = Path.Combine(root, "child.pid");
            IWhisperTranscriber whisper = new WhisperTranscriber(root, TimeSpan.FromSeconds(5));
            var token = CancellationToken.None;
            Run("missing executable", () => Expect<InvalidOperationException>(Setup, () => whisper.TranscribeAsync(Audio, token).GetAwaiter().GetResult()));
            File.Copy(Path.Combine(args[0], "whisper-cli.exe"), exe);
            Run("missing model", () => Expect<InvalidOperationException>(Setup, () => whisper.TranscribeAsync(Audio, token).GetAwaiter().GetResult()));
            File.WriteAllText(model, "success");
            Run("UTF-8 transcript, exact stdin WAV and no output files", () => {
                Equal("¡Hola, qué tal! Hello.", whisper.TranscribeAsync(Audio, token).GetAwaiter().GetResult());
                Equal("ggml-base.bin,whisper-cli.exe", string.Join(",", Directory.GetFileSystemEntries(root).Select(Path.GetFileName).OrderBy(n => n)));
                Equal("success", File.ReadAllText(model));
                Equal("00800D1A", BitConverter.ToString(Audio).Replace("-", ""));
            });
            Run("blank transcript", () => {
                File.WriteAllText(model, "empty");
                Equal("", whisper.TranscribeAsync(Audio, token).GetAwaiter().GetResult());
            });
            Run("nonzero exit discards transcript and diagnostic", () => {
                File.WriteAllText(model, "fail");
                Expect<InvalidOperationException>(Failed, () => whisper.TranscribeAsync(Audio, token).GetAwaiter().GetResult());
            });
            Run("upstream decode error can exit zero", () => {
                File.WriteAllText(model, "decode");
                Expect<InvalidOperationException>(Failed, () => whisper.TranscribeAsync(Audio, token).GetAwaiter().GetResult());
            });
            Run("reject absent, empty, odd and oversized PCM", () => {
                foreach (var invalid in new[] { null, new byte[0], new byte[1], new byte[3840002] })
                    Expect<InvalidOperationException>(InvalidAudio, () => whisper.TranscribeAsync(invalid, token).GetAwaiter().GetResult());
                Equal("decode", File.ReadAllText(model));
                Equal(false, File.Exists(pidFile));
            });
            foreach (string mode in new[] { "stdout", "stderr" })
                Run(mode + " limit", () => {
                    File.WriteAllText(model, mode);
                    Expect<InvalidOperationException>(Overflow, () => whisper.TranscribeAsync(Audio, token).GetAwaiter().GetResult());
                });
            Run("pre-cancellation wins without starting CLI", () => {
                File.WriteAllText(model, "hang");
                using (var cancel = new CancellationTokenSource())
                {
                    cancel.Cancel();
                    Expect<OperationCanceledException>(null, () => whisper.TranscribeAsync(Audio, cancel.Token).GetAwaiter().GetResult());
                    Equal(false, File.Exists(pidFile));
                }
            });
            Run("timeout kills child even with blocked stdin", () => {
                IWhisperTranscriber shortRun = new WhisperTranscriber(root, TimeSpan.FromSeconds(2));
                Expect<TimeoutException>(TimedOut, () => shortRun.TranscribeAsync(new byte[3840000], token).GetAwaiter().GetResult());
                CheckExited(pidFile);
                File.Delete(pidFile);
            });
            Run("in-flight cancellation kills child even with blocked stdin", () => {
                using (var cancel = new CancellationTokenSource())
                {
                    var pending = whisper.TranscribeAsync(new byte[3840000], cancel.Token);
                    try
                    {
                        if (!SpinWait.SpinUntil(() => File.Exists(pidFile) && new FileInfo(pidFile).Length > 0, 3000))
                            throw new Exception("Child did not start");
                    }
                    finally { cancel.Cancel(); }
                    Expect<OperationCanceledException>(null, () => pending.GetAwaiter().GetResult());
                    CheckExited(pidFile);
                }
            });
            Console.WriteLine("{0}/12 passed.", 12 - failures);
            return failures == 0 ? 0 : 1;
        }

        private static void CheckExited(string pidFile)
        {
            int pid = int.Parse(File.ReadAllText(pidFile));
            Process child;
            try { child = Process.GetProcessById(pid); }
            catch (ArgumentException) { return; }
            using (child) Equal(true, child.HasExited);
        }

        private static void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.Error.WriteLine("FAIL " + name + ": " + error); }
        }

        private static void Expect<T>(string message, Action action) where T : Exception
        {
            try { action(); }
            catch (T error) { if (message != null) Equal(message, error.Message); return; }
            throw new Exception("Expected " + typeof(T).Name);
        }

        private static void Equal<T>(T expected, T actual)
        {
            if (!object.Equals(expected, actual)) throw new Exception("Expected [" + expected + "] but got [" + actual + "]");
        }
    }
}
#endif
