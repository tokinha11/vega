using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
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

            token.ThrowIfCancellationRequested();
            var clock = Stopwatch.StartNew();
            using (var input = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable))
            using (var output = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable))
            using (var error = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable))
            using (var child = Start(exe, runtime, input, output, error))
            {
                Task pipes = null;
                try
                {
                    input.DisposeLocalCopyOfClientHandle();
                    output.DisposeLocalCopyOfClientHandle();
                    error.DisposeLocalCopyOfClientHandle();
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
                        if (pipes.IsCompleted && Exited(child, 0)) break;
                        if (clock.Elapsed >= timeout)
                            throw new TimeoutException("Whisper tardó demasiado en transcribir el audio.");
                        await Task.Delay(25, token).ConfigureAwait(false);
                    }
                    token.ThrowIfCancellationRequested();
                    uint exitCode;
                    if (!GetExitCodeProcess(child, out exitCode) || exitCode != 0 ||
                        (await stderr.ConfigureAwait(false)).Contains("error: failed to read audio file"))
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

        private static SafeWaitHandle Start(string exe, string directory, AnonymousPipeServerStream input,
            AnonymousPipeServerStream output, AnonymousPipeServerStream error)
        {
            // Framework Process.Start wraps stdin in an autoflushed StreamWriter. Pass only
            // these three pipe ends to the child, with no writer that can emit a BOM.
            var env = new ProcessStartInfo().EnvironmentVariables;
            env.Remove("GGML_BACKEND_PATH");
            env["PATH"] = Environment.SystemDirectory;
            string block = string.Join("\0", env.Keys.Cast<string>().OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                .Select(key => key + "=" + env[key])) + "\0"; // The marshaler adds the final NUL.
            // In v1.9.2 stdin defaults the basename to "-", which disables the stdout
            // transcript callback. Set a basename but request no output files.
            var command = new StringBuilder("\"" + exe + "\" -m " + Model + " -f - -l auto -ng -np -nt -of vega");
            var handles = new[] { input.ClientSafePipeHandle.DangerousGetHandle(),
                output.ClientSafePipeHandle.DangerousGetHandle(), error.ClientSafePipeHandle.DangerousGetHandle() };
            var size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            if (size == IntPtr.Zero) throw new InvalidOperationException(Setup);
            var list = Marshal.AllocHGlobal(size);
            var pinned = default(GCHandle);
            bool initialized = false;
            try
            {
                initialized = InitializeProcThreadAttributeList(list, 1, 0, ref size);
                pinned = GCHandle.Alloc(handles, GCHandleType.Pinned);
                if (!initialized || !UpdateProcThreadAttribute(list, 0, new IntPtr(0x20002), // HANDLE_LIST
                    pinned.AddrOfPinnedObject(), new IntPtr(handles.Length * IntPtr.Size), IntPtr.Zero, IntPtr.Zero))
                    throw new InvalidOperationException(Setup);
                var startup = new StartupInfoEx {
                    Size = Marshal.SizeOf(typeof(StartupInfoEx)), Flags = 0x100, // STARTF_USESTDHANDLES
                    Input = handles[0], Output = handles[1], Error = handles[2], Attributes = list
                };
                ProcessInfo process;
                // CREATE_NO_WINDOW | EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT
                if (!CreateProcessW(exe, command, IntPtr.Zero, IntPtr.Zero, true, 0x08080400,
                    block, directory, ref startup, out process)) throw new InvalidOperationException(Setup);
                using (var thread = new SafeWaitHandle(process.Thread, true))
                    return new SafeWaitHandle(process.Process, true);
            }
            finally
            {
                if (initialized) DeleteProcThreadAttributeList(list);
                if (pinned.IsAllocated) pinned.Free();
                Marshal.FreeHGlobal(list);
            }
        }

        private static bool Exited(SafeWaitHandle child, uint waitMs)
        {
            uint result = WaitForSingleObject(child, waitMs);
            if (result == 0) return true;
            if (result == 258) return false; // WAIT_TIMEOUT
            throw new InvalidOperationException(Failed);
        }

        private static void Stop(SafeWaitHandle child)
        {
            if (Exited(child, 0)) return;
            if (!TerminateProcess(child, 1) && Exited(child, 0)) return;
            if (!Exited(child, 2000)) throw new InvalidOperationException("No se pudo detener Whisper.");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfoEx
        {
            internal int Size;
            internal IntPtr Reserved, Desktop, Title;
            internal int X, Y, Width, Height, Columns, Rows, Fill, Flags;
            internal short ShowWindow, ReservedSize;
            internal IntPtr ReservedBytes, Input, Output, Error, Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo
        {
            internal IntPtr Process, Thread;
            internal int ProcessId, ThreadId;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool CreateProcessW(string exe, StringBuilder command, IntPtr processAttributes,
            IntPtr threadAttributes, bool inherit, uint flags, string environment, string directory,
            ref StartupInfoEx startup, out ProcessInfo process);
        [DllImport("kernel32.dll")] private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll")] private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags,
            IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returnedSize);
        [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(SafeWaitHandle process, uint milliseconds);
        [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(SafeWaitHandle process, out uint exitCode);
        [DllImport("kernel32.dll")] private static extern bool TerminateProcess(SafeWaitHandle process, uint exitCode);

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
