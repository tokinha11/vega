using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Vega
{
    internal interface IWhisperTranscriber
    {
        // Headerless little-endian 16 kHz mono PCM16. Keep the buffer unchanged until the task ends.
        Task<string> TranscribeAsync(byte[] pcm16, CancellationToken token);
    }

    internal sealed class WhisperTranscriber : IWhisperTranscriber
    {
        internal const int SampleRate = 16000;
        internal const int MaxSeconds = 120;
        internal const int MaxPcmBytes = SampleRate * 2 * MaxSeconds;
        private const int MaxOutputBytes = 64 * 1024; // Per pipe, including diagnostics.
        private const string Model = "ggml-base.bin";
        private const string Setup = "No se pudo iniciar Whisper. Ejecuta setup-dictation.cmd.";
        private const string Failed = "No se pudo transcribir el audio con Whisper.";
        private readonly string runtime;
        private readonly TimeSpan timeout;

        internal WhisperTranscriber() : this(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Whisper"),
            TimeSpan.FromMinutes(2)) { }

        internal WhisperTranscriber(string runtime, TimeSpan timeout)
        {
            this.runtime = Path.GetFullPath(runtime);
            this.timeout = timeout;
        }

        public Task<string> TranscribeAsync(byte[] pcm16, CancellationToken token)
        {
            return Task.Run(async () => {
                token.ThrowIfCancellationRequested();
                if (pcm16 == null || pcm16.Length == 0 || pcm16.Length > MaxPcmBytes || pcm16.Length % 2 != 0)
                    throw new InvalidOperationException("Se requiere audio PCM de 16 bits, mono, a 16 kHz, de hasta 120 segundos.");
                try { return await RunAsync(pcm16, token).ConfigureAwait(false); }
                catch (IOException) { throw new InvalidOperationException(Failed); }
            }, token);
        }

        private async Task<string> RunAsync(byte[] pcm16, CancellationToken token)
        {
            string exe = Path.Combine(runtime, "whisper-cli.exe");
            if (!File.Exists(exe) || !File.Exists(Path.Combine(runtime, Model)))
                throw new InvalidOperationException(Setup);

            var start = new ProcessStartInfo(exe) {
                // In v1.9.2, stdin also defaults the output basename to "-", disabling the
                // stdout segment callback. A basename restores it; without output-format flags
                // the CLI never creates a file. Resolve the model relative to the runtime folder.
                Arguments = "-m " + Model + " -f - -l auto -ng -np -nt -of vega",
                WorkingDirectory = runtime,
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.EnvironmentVariables.Remove("GGML_BACKEND_PATH");
            start.EnvironmentVariables["PATH"] = Environment.SystemDirectory;

            token.ThrowIfCancellationRequested();
            using (var child = new Process { StartInfo = start })
            {
                var clock = Stopwatch.StartNew();
                try { if (!child.Start()) throw new InvalidOperationException(Setup); }
                catch (Win32Exception) { throw new InvalidOperationException(Setup); }

                Task pipes = null;
                try
                {
                    var input = child.StandardInput.BaseStream;
                    var output = child.StandardOutput.BaseStream;
                    var error = child.StandardError.BaseStream;
                    // Framework process pipes can block in native I/O. Drain both outputs while
                    // writing, and supervise independently so a blocked write cannot delay Esc.
                    var write = Task.Factory.StartNew(() => WriteWav(input, pcm16), CancellationToken.None,
                        TaskCreationOptions.LongRunning, TaskScheduler.Default);
                    var stdout = ReadPipe(output);
                    var stderr = ReadPipe(error);
                    pipes = Task.WhenAll(write, stdout, stderr);
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        if (stdout.IsFaulted) await stdout.ConfigureAwait(false);
                        if (stderr.IsFaulted) await stderr.ConfigureAwait(false);
                        if (pipes.IsCompleted && child.HasExited) break;
                        if (clock.Elapsed >= timeout)
                            throw new TimeoutException("Whisper tardó demasiado en transcribir el audio.");
                        await Task.Delay(25, token).ConfigureAwait(false);
                    }
                    token.ThrowIfCancellationRequested();
                    if (child.ExitCode != 0 || (await stderr.ConfigureAwait(false)).Contains("error: failed to read audio file"))
                        throw new InvalidOperationException(Failed);
                    await write.ConfigureAwait(false);
                    return (await stdout.ConfigureAwait(false)).Trim();
                }
                finally
                {
                    Stop(child);
                    // A stopped child closes the other end of every pipe. Let the workers release
                    // their buffers and observe faults without replacing the original exception.
                    if (pipes != null)
                    {
                        try { pipes.Wait(2000); }
                        catch (AggregateException) { }
                    }
                }
            }
        }

        private static void Stop(Process child)
        {
            try
            {
                if (child.HasExited) return;
                try { child.Kill(); }
                catch (InvalidOperationException) { if (!child.HasExited) throw; }
                catch (Win32Exception) { if (!child.HasExited) throw; }
                if (child.WaitForExit(2000)) return;
            }
            catch (Win32Exception) { }
            throw new InvalidOperationException("No se pudo detener Whisper.");
        }

        private static Task<string> ReadPipe(Stream stream)
        {
            return Task.Factory.StartNew(() => {
                using (stream)
                using (var data = new MemoryStream())
                {
                    var block = new byte[4096];
                    int count;
                    while ((count = stream.Read(block, 0, block.Length)) != 0)
                    {
                        if (data.Length + count > MaxOutputBytes)
                            throw new InvalidOperationException("Whisper produjo demasiados datos.");
                        data.Write(block, 0, count);
                    }
                    return Encoding.UTF8.GetString(data.GetBuffer(), 0, (int)data.Length);
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        private static void WriteWav(Stream stream, byte[] pcm16)
        {
            using (var wav = new BinaryWriter(stream))
            {
                wav.Write(0x46464952); // RIFF
                wav.Write(36 + pcm16.Length);
                wav.Write(0x45564157); // WAVE
                wav.Write(0x20746d66); // fmt
                wav.Write(16);
                wav.Write((short)1); // PCM
                wav.Write((short)1); // mono
                wav.Write(SampleRate);
                wav.Write(SampleRate * 2);
                wav.Write((short)2); // block alignment
                wav.Write((short)16);
                wav.Write(0x61746164); // data
                wav.Write(pcm16.Length);
                wav.Write(pcm16);
            }
        }
    }
}
