using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Vega
{
    internal static partial class DictationTests
    {
        private static int total, failures;
        private const int MaxBytes = 3840000;

        private static int Main()
        {
            Run("manual stop, meter, final PCM and processing", ManualStop);
            Run("120-second deadline with no fresh buffer", Deadline);
            Run("PCM cap even before the deadline", ByteCap);
            Run("no samples skips Whisper", () => {
                var mic = new Mic();
                var whisper = new Whisper();
                var session = Start(mic, whisper, clock: () => TimeSpan.FromSeconds(120));
                Equal("", Result(session));
                Equal(true, mic.Stopped && mic.Closed);
                Equal(null, whisper.Audio);
            });
            Run("pre-cancel never opens the mic", () => {
                var whisper = new Whisper();
                var session = new DictationSession(() => { throw new Exception("opened"); }, whisper,
                    new CancellationToken(true), () => TimeSpan.Zero);
                Cancelled(session);
                Equal(null, whisper.Audio);
            });
            Run("cancel while opening closes capture without Whisper", CancelOpening);
            Run("cancel while recording closes capture without flushing or Whisper", CancelRecording);
            Run("cancel during Whisper discards even a late successful result", CancelWhisper);
            Run("read failure closes capture and does not invoke Whisper", () => {
                var mic = new Mic { ReadBlock = (data, offset, count) => { throw new InvalidOperationException("read error"); } };
                var whisper = new Whisper();
                var session = Start(mic, whisper);
                Expect<InvalidOperationException>("read error", () => Result(session));
                Equal(true, mic.Closed);
                Equal(null, whisper.Audio);
                Equal(DictationState.Finished, session.Status.State);
            });
            Run("Whisper error propagates and releases PCM", () => {
                var mic = new Mic { Tail = true };
                var whisper = new Whisper { Reply = () => { throw new InvalidOperationException("Whisper error"); } };
                var session = Start(mic, whisper, clock: () => TimeSpan.FromSeconds(120));
                Expect<InvalidOperationException>("Whisper error", () => Result(session));
                Equal(true, mic.Closed);
                Equal(true, whisper.Audio.All(value => value == 0));
                Equal(DictationState.Finished, session.Status.State);
            });
            NativeCases();
            Console.WriteLine("{0}/{1} passed.", total - failures, total);
            return failures == 0 ? 0 : 1;
        }

        private static void ManualStop()
        {
            var mic = new Mic { Initial = true, Tail = true };
            var whisper = new Whisper();
            using (var started = new ManualResetEventSlim())
            {
                var pending = new TaskCompletionSource<string>();
                whisper.Reply = () => { started.Set(); return pending.Task; };
                var session = Start(mic, whisper, clock: () => TimeSpan.FromSeconds(3));
                try
                {
                    Until(() => session.Status.Peak == 1, "meter");
                    Equal(DictationState.Recording, session.Status.State);
                    Equal(TimeSpan.FromSeconds(3), session.Status.Elapsed);
                    session.Stop();
                    Equal(true, started.Wait(3000));
                    Equal(DictationState.Transcribing, session.Status.State);
                    Equal(0.0, session.Status.Peak);
                    Equal(TimeSpan.FromSeconds(3), session.Status.Elapsed);
                    Equal(true, mic.Stopped && mic.Closed);
                    Equal("00-80-0D-1A", whisper.Hex);
                    pending.SetResult("¡Hola! Hello.");
                    Equal("¡Hola! Hello.", Result(session));
                    Equal(DictationState.Finished, session.Status.State);
                    Equal(true, whisper.Audio.All(value => value == 0));
                }
                finally { session.Stop(); pending.TrySetResult(""); }
            }
        }

        private static void Deadline()
        {
            long ticks = TimeSpan.FromMilliseconds(119999).Ticks;
            var mic = new Mic { Initial = true };
            var whisper = new Whisper();
            var session = Start(mic, whisper, clock: () => TimeSpan.FromTicks(Interlocked.Read(ref ticks)));
            try
            {
                Until(() => session.Status.Peak == 1, "119.999-second meter");
                Equal(TimeSpan.FromMilliseconds(119999), session.Status.Elapsed);
                Equal(false, session.Completion.IsCompleted);
                Interlocked.Exchange(ref ticks, TimeSpan.FromSeconds(120).Ticks);
                Equal("ok", Result(session));
                Equal(TimeSpan.FromSeconds(120), session.Status.Elapsed);
                Equal("00-80", whisper.Hex);
                Equal(true, mic.Stopped && mic.Closed);
            }
            finally { session.Stop(); }
        }

        private static void ByteCap()
        {
            var mic = new Mic { ReadBlock = (data, offset, count) => {
                int size = Math.Min(8192, count);
                data[offset + size - 1] = 42;
                return size;
            } };
            var whisper = new Whisper { Inspect = data => Equal((byte)42, data[data.Length - 1]) };
            var session = Start(mic, whisper);
            Equal("ok", Result(session));
            Equal(MaxBytes, whisper.Audio.Length);
            Equal(true, mic.Stopped && mic.Closed);
        }

        private static void CancelOpening()
        {
            using (var cancel = new CancellationTokenSource())
            using (var entering = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                var mic = new Mic { Opening = () => { entering.Set(); Equal(true, release.Wait(3000)); } };
                var whisper = new Whisper();
                var session = Start(mic, whisper, cancel.Token);
                try { Equal(true, entering.Wait(3000)); cancel.Cancel(); }
                finally { release.Set(); }
                Cancelled(session);
                Equal(true, mic.Closed);
                Equal(null, whisper.Audio);
            }
        }

        private static void CancelRecording()
        {
            using (var cancel = new CancellationTokenSource())
            {
                var mic = new Mic { Initial = true, Tail = true };
                var whisper = new Whisper();
                var session = Start(mic, whisper, cancel.Token);
                try { Until(() => session.Status.Peak == 1, "recording"); }
                finally { cancel.Cancel(); }
                Cancelled(session);
                Equal(true, mic.Closed);
                Equal(false, mic.Stopped);
                Equal(null, whisper.Audio);
            }
        }

        private static void CancelWhisper()
        {
            using (var cancel = new CancellationTokenSource())
            using (var entered = new ManualResetEventSlim())
            {
                var mic = new Mic { Tail = true };
                var pending = new TaskCompletionSource<string>();
                var whisper = new Whisper { Reply = () => { entered.Set(); return pending.Task; } };
                var session = Start(mic, whisper, cancel.Token, () => TimeSpan.FromSeconds(120));
                try
                {
                    Equal(true, entered.Wait(3000));
                    Equal(true, mic.Closed);
                    Equal(cancel.Token, whisper.Token);
                    cancel.Cancel();
                    Equal(false, session.Completion.IsCompleted);
                    Equal("0D-1A", BitConverter.ToString(whisper.Audio));
                }
                finally { pending.SetResult("stale"); }
                Cancelled(session);
                Equal(true, whisper.Audio.All(value => value == 0));
            }
        }

        private static DictationSession Start(Mic mic, Whisper whisper,
            CancellationToken token = default(CancellationToken), Func<TimeSpan> clock = null)
        {
            int caller = Thread.CurrentThread.ManagedThreadId;
            return new DictationSession(() => {
                mic.Owner = Thread.CurrentThread.ManagedThreadId;
                Equal(false, caller == mic.Owner);
                return mic;
            }, whisper, token, clock ?? (() => TimeSpan.Zero));
        }

        private static string Result(DictationSession session)
        {
            Until(() => session.Completion.IsCompleted, "completion");
            return session.Completion.GetAwaiter().GetResult();
        }

        private static void Cancelled(DictationSession session)
        {
            Expect<OperationCanceledException>(null, () => Result(session));
            Equal(true, session.Completion.IsCanceled);
            Equal(DictationState.Finished, session.Status.State);
        }

        private sealed class Mic : IMicrophoneCapture
        {
            internal bool Initial, Tail, Stopped, Closed;
            internal int Owner;
            internal Action Opening;
            internal Func<byte[], int, int, int> ReadBlock;
            public void Start() { CheckOwner(); if (Opening != null) Opening(); }
            public int Read(byte[] data, int offset, int count)
            {
                CheckOwner();
                if (Stopped && Tail) { Tail = false; data[offset] = 0x0d; data[offset + 1] = 0x1a; return 2; }
                if (Initial) { Initial = false; data[offset + 1] = 0x80; return 2; }
                return ReadBlock == null ? 0 : ReadBlock(data, offset, count);
            }
            public void Stop() { CheckOwner(); Equal(false, Stopped); Stopped = true; }
            public void Dispose() { CheckOwner(); Equal(false, Closed); Closed = true; }
            private void CheckOwner() { Equal(Owner, Thread.CurrentThread.ManagedThreadId); }
        }

        private sealed class Whisper : IWhisperTranscriber
        {
            internal byte[] Audio;
            internal string Hex;
            internal CancellationToken Token;
            internal Func<Task<string>> Reply;
            internal Action<byte[]> Inspect;
            public Task<string> TranscribeAsync(byte[] pcm16, CancellationToken token)
            {
                Equal(null, Audio);
                Audio = pcm16;
                Token = token;
                if (Inspect != null) Inspect(pcm16);
                else Hex = BitConverter.ToString(pcm16);
                return Reply == null ? Task.FromResult("ok") : Reply();
            }
        }

        private static void Until(Func<bool> condition, string what)
        {
            if (!SpinWait.SpinUntil(condition, 3000)) throw new TimeoutException("Timed out waiting for " + what);
        }
        private static void Run(string name, Action test)
        {
            total++;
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
