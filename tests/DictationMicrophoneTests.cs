using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vega
{
    internal static partial class DictationTests
    {
        private static void NativeCases()
        {
            Run("WinMM mapper format, FIFO recycling, reset tail and release", () => {
                var native = new Native();
                using (var capture = new MicrophoneCapture(native))
                {
                    capture.Start();
                    var data = new byte[8];
                    Equal(0, capture.Read(data, 0, data.Length));
                    native.Fill(0, 0x8000);
                    Equal(2, capture.Read(data, 2, 6));
                    Equal("00-00-00-80-00-00-00-00", BitConverter.ToString(data));
                    Equal(4, native.Adds);
                    native.Fill(0, 0x1a0d);
                    capture.Stop();
                    Equal(2, capture.Read(data, 4, 4));
                    Equal("00-00-00-80-0D-1A-00-00", BitConverter.ToString(data));
                    Equal(0, capture.Read(data, 6, 2));
                    Equal(4, native.Adds);
                }
                Equal("open prepare add prepare add prepare add start add reset unprepare unprepare unprepare close",
                    string.Join(" ", native.Calls));
                Equal(0, native.Prepared.Count);
                Equal(0, native.Queued.Count);
            });
            Run("WinMM rolls back a partially queued start", () => {
                var native = new Native { FailAdd = 2 };
                var capture = new MicrophoneCapture(native);
                try
                {
                    Expect<InvalidOperationException>("No se pudo usar el micrófono. Comprueba el dispositivo y sus permisos.", capture.Start);
                }
                finally { capture.Dispose(); }
                capture.Dispose();
                Equal("open prepare add prepare add reset unprepare unprepare close", string.Join(" ", native.Calls));
                Equal(0, native.Prepared.Count);
                Equal(0, native.Queued.Count);
            });
            Run("WinMM reset failure still attempts unprepare and close", () => {
                var native = new Native { ResetError = 1 };
                var capture = new MicrophoneCapture(native);
                capture.Start();
                Expect<InvalidOperationException>("No se pudo usar el micrófono. Comprueba el dispositivo y sus permisos.", capture.Dispose);
                Equal("open prepare add prepare add prepare add start reset unprepare unprepare unprepare close",
                    string.Join(" ", native.Calls));
                Equal(0, native.Prepared.Count);
                Equal(0, native.Queued.Count);
            });
            Run("WinMM missing, denied, busy and generic open errors", () => {
                OpenError(2, "No se encontró un micrófono.");
                OpenError(6, "No se encontró un micrófono.");
                OpenError(0x80070005, "No hay permiso para usar el micrófono.");
                OpenError(4, "El micrófono está ocupado.");
                OpenError(1, "No se pudo usar el micrófono. Comprueba el dispositivo y sus permisos.");
            });
        }

        private static void OpenError(uint code, string message)
        {
            var native = new Native { OpenError = code };
            var whisper = new Whisper();
            var session = new DictationSession(() => new MicrophoneCapture(native), whisper,
                CancellationToken.None, () => TimeSpan.Zero);
            Expect<InvalidOperationException>(message, () => Result(session));
            Equal("open", string.Join(" ", native.Calls));
            Equal(null, whisper.Audio);
            Equal(DictationState.Finished, session.Status.State);
        }

        private sealed class Native : IWaveIn
        {
            private static readonly IntPtr Handle = new IntPtr(7);
            private const int Flags = 24, Recorded = 12; // x64 WAVEHDR ABI, independent of production struct.
            internal readonly List<string> Calls = new List<string>();
            internal readonly List<IntPtr> Prepared = new List<IntPtr>();
            internal readonly List<IntPtr> Queued = new List<IntPtr>();
            internal uint OpenError, ResetError;
            internal int FailAdd, Adds;

            public uint Open(out IntPtr device, UIntPtr mapper, ref WaveInFormat format)
            {
                Calls.Add("open");
                Equal((ulong)uint.MaxValue, mapper.ToUInt64());
                Equal(18, Marshal.SizeOf(typeof(WaveInFormat)));
                Equal("1/1/16000/32000/2/16/0", string.Join("/", format.Tag, format.Channels,
                    format.SamplesPerSecond, format.BytesPerSecond, format.BlockAlign, format.BitsPerSample, format.ExtraSize));
                device = OpenError == 0 ? Handle : IntPtr.Zero;
                return OpenError;
            }
            public uint Prepare(IntPtr device, IntPtr header)
            {
                Call(device, "prepare");
                Equal(false, Prepared.Contains(header));
                Equal(640, Marshal.ReadInt32(header, 8));
                Equal(0, Marshal.ReadInt32(header, Flags));
                Marshal.WriteInt32(header, Flags, 2);
                Prepared.Add(header);
                return 0;
            }
            public uint Add(IntPtr device, IntPtr header)
            {
                Call(device, "add");
                Equal(true, Prepared.Contains(header));
                if (++Adds == FailAdd) return 1;
                Equal(false, Queued.Contains(header));
                Marshal.WriteInt32(header, Recorded, 0);
                Marshal.WriteInt32(header, Flags, 18);
                Queued.Add(header);
                return 0;
            }
            public uint Start(IntPtr device) { Call(device, "start"); return 0; }
            public uint Reset(IntPtr device)
            {
                Call(device, "reset");
                while (Queued.Count != 0) Fill(0, null);
                return ResetError;
            }
            public uint Unprepare(IntPtr device, IntPtr header)
            {
                Call(device, "unprepare");
                Equal(false, Queued.Contains(header));
                Equal(true, Prepared.Remove(header));
                return 0;
            }
            public uint Close(IntPtr device)
            {
                Call(device, "close");
                Equal(0, Prepared.Count);
                return 0;
            }
            internal void Fill(int index, int? sample)
            {
                var header = Queued[index];
                Queued.RemoveAt(index);
                if (sample.HasValue) Marshal.WriteInt16(Marshal.ReadIntPtr(header), unchecked((short)sample.Value));
                Marshal.WriteInt32(header, Recorded, sample.HasValue ? 2 : 0);
                Marshal.WriteInt32(header, Flags, 3);
            }
            private void Call(IntPtr device, string name) { Equal(Handle, device); Calls.Add(name); }
        }
    }
}
