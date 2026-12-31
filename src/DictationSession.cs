using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Vega
{
    internal enum DictationState { Starting, Recording, Transcribing, Finished }

    internal sealed class DictationStatus
    {
        internal readonly DictationState State;
        internal readonly TimeSpan Elapsed;
        internal readonly double Peak;

        internal DictationStatus(DictationState state, TimeSpan elapsed, double peak)
        {
            State = state;
            Elapsed = elapsed;
            Peak = peak;
        }
    }

    // One instance per take. Poll Status from the UI; there are no posted callbacks.
    // Cancel the caller's token on Esc/close and await Completion to join cleanup.
    // Only apply the result if this is still the active take and its token is not cancelled.
    internal sealed class DictationSession
    {
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(WhisperTranscriber.MaxSeconds);
        private volatile DictationStatus status = new DictationStatus(DictationState.Starting, TimeSpan.Zero, 0);
        private volatile bool stopRequested;

        internal DictationSession(IWhisperTranscriber whisper, CancellationToken token)
            : this(() => new MicrophoneCapture(), whisper, token, null) { }

        internal DictationSession(Func<IMicrophoneCapture> capture, IWhisperTranscriber whisper,
            CancellationToken token, Func<TimeSpan> elapsed)
        {
            Completion = Task.Factory.StartNew(() => RunAsync(capture, whisper, token, elapsed),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        }

        internal Task<string> Completion { get; private set; }
        internal DictationStatus Status { get { return status; } }
        internal void Stop() { stopRequested = true; }

        private async Task<string> RunAsync(Func<IMicrophoneCapture> capture, IWhisperTranscriber whisper,
            CancellationToken token, Func<TimeSpan> elapsed)
        {
            byte[] audio = null;
            try
            {
                audio = Record(capture, token, elapsed);
                token.ThrowIfCancellationRequested();
                if (audio.Length == 0) return "";
                status = new DictationStatus(DictationState.Transcribing, status.Elapsed, 0);
                string text = await whisper.TranscribeAsync(audio, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return text;
            }
            finally
            {
                if (audio != null) Array.Clear(audio, 0, audio.Length);
                status = new DictationStatus(DictationState.Finished, status.Elapsed, 0);
            }
        }

        private byte[] Record(Func<IMicrophoneCapture> capture, CancellationToken token, Func<TimeSpan> elapsed)
        {
            var audio = new byte[WhisperTranscriber.MaxPcmBytes];
            int used = 0;
            try
            {
                token.ThrowIfCancellationRequested();
                using (var mic = capture())
                {
                    token.ThrowIfCancellationRequested();
                    mic.Start();
                    var clock = Stopwatch.StartNew();
                    if (elapsed == null) elapsed = () => clock.Elapsed;
                    double peak = 0;
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        TimeSpan time = elapsed();
                        if (time > Limit) time = Limit;
                        if (stopRequested || time >= Limit || used == audio.Length)
                        {
                            status = new DictationStatus(DictationState.Recording, time, peak);
                            break;
                        }
                        int count = mic.Read(audio, used, audio.Length - used);
                        if (count != 0) peak = Peak(audio, used, count);
                        used += count;
                        status = new DictationStatus(DictationState.Recording, time, peak);
                        if (count == 0) Thread.Sleep(10);
                    }
                    token.ThrowIfCancellationRequested();
                    mic.Stop();
                    while (used < audio.Length)
                    {
                        token.ThrowIfCancellationRequested();
                        int count = mic.Read(audio, used, audio.Length - used);
                        if (count == 0) break;
                        used += count;
                    }
                }
                token.ThrowIfCancellationRequested();
                if (used == audio.Length)
                {
                    var full = audio;
                    audio = null; // Transfer ownership to RunAsync.
                    return full;
                }
                var exact = new byte[used];
                Buffer.BlockCopy(audio, 0, exact, 0, used);
                return exact;
            }
            finally { if (audio != null) Array.Clear(audio, 0, audio.Length); }
        }

        private static double Peak(byte[] audio, int offset, int count)
        {
            int peak = 0;
            for (int i = offset; i < offset + count; i += 2)
            {
                int sample = (short)(audio[i] | audio[i + 1] << 8);
                peak = Math.Max(peak, Math.Abs(sample));
            }
            return peak / 32768.0;
        }
    }
}
