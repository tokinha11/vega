using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vega
{
    // All operations run on the take's capture thread. Read never waits and returns
    // whole PCM16 samples; zero means no data ready. Stop returns the queued tail.
    internal interface IMicrophoneCapture : IDisposable
    {
        void Start();
        int Read(byte[] data, int offset, int count);
        void Stop();
    }

    internal sealed class MicrophoneCapture : IMicrophoneCapture
    {
        private const int BlockBytes = WhisperTranscriber.SampleRate * 2 / 50; // 20 ms
        private const int Done = 1; // WHDR_DONE
        private const string Failed = "No se pudo usar el micrófono. Comprueba el dispositivo y sus permisos.";
        private static readonly byte[] Silence = new byte[BlockBytes];
        private static readonly int HeaderSize = Marshal.SizeOf(typeof(WaveInHeader));
        private static readonly int Flags = Marshal.OffsetOf(typeof(WaveInHeader), "Flags").ToInt32();
        private static readonly int Recorded = Marshal.OffsetOf(typeof(WaveInHeader), "Recorded").ToInt32();
        private readonly IWaveIn native;
        private readonly BufferSlot[] slots = new BufferSlot[3];
        private readonly Queue<BufferSlot> queued = new Queue<BufferSlot>(3);
        private IntPtr device;
        private bool reset;

        internal MicrophoneCapture() : this(new WaveIn()) { }
        internal MicrophoneCapture(IWaveIn native) { this.native = native; }

        public void Start()
        {
            var format = new WaveInFormat {
                Tag = 1, Channels = 1, SamplesPerSecond = WhisperTranscriber.SampleRate,
                BytesPerSecond = WhisperTranscriber.SampleRate * 2, BlockAlign = 2, BitsPerSample = 16
            };
            IntPtr opened;
            uint code = native.Open(out opened, new UIntPtr(uint.MaxValue), ref format); // WAVE_MAPPER
            switch (code)
            {
                case 2: // MMSYSERR_BADDEVICEID
                case 6: throw new InvalidOperationException("No se encontró un micrófono."); // MMSYSERR_NODRIVER
                case 4: throw new InvalidOperationException("El micrófono está ocupado."); // MMSYSERR_ALLOCATED
                case 0x80070005: throw new InvalidOperationException("No hay permiso para usar el micrófono.");
            }
            Check(code);
            device = opened;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i] = new BufferSlot();
                slot.Data = Marshal.AllocHGlobal(BlockBytes);
                slot.Header = Marshal.AllocHGlobal(HeaderSize);
                Marshal.StructureToPtr(new WaveInHeader { Data = slot.Data, Length = BlockBytes }, slot.Header, false);
                Check(native.Prepare(device, slot.Header));
                slot.Prepared = true;
                Enqueue(slot);
            }
            Check(native.Start(device));
        }

        public int Read(byte[] data, int offset, int count)
        {
            while (queued.Count != 0)
            {
                var slot = queued.Peek();
                if ((Marshal.ReadInt32(slot.Header, Flags) & Done) == 0) break;
                Thread.MemoryBarrier(); // Read the payload only after the driver returns ownership.
                queued.Dequeue();
                int bytes = Marshal.ReadInt32(slot.Header, Recorded);
                if (bytes < 0 || bytes > BlockBytes || (bytes & 1) != 0)
                    throw new InvalidOperationException(Failed);
                int copied = Math.Min(bytes, count);
                if (copied != 0) Marshal.Copy(slot.Data, data, offset, copied);
                if (!reset) Enqueue(slot);
                // A reset can return empty buffers as well as a partial block.
                if (copied != 0 || !reset) return copied;
            }
            return 0;
        }

        public void Stop()
        {
            Check(native.Reset(device));
            reset = true;
        }

        public void Dispose()
        {
            if (device == IntPtr.Zero) return;
            bool failed = !reset && native.Reset(device) != 0;
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                if (slot.Prepared && native.Unprepare(device, slot.Header) == 0) slot.Prepared = false;
                if (!slot.Prepared) slot.Release();
                else failed = true;
            }
            if (native.Close(device) == 0)
            {
                device = IntPtr.Zero;
                foreach (var slot in slots)
                    if (slot != null) slot.Release();
                queued.Clear();
            }
            else failed = true;
            // If the driver rejects both unprepare and close, it can still write to those
            // buffers. Report the failure rather than freeing memory it may still own.
            if (failed) throw new InvalidOperationException(Failed);
        }

        private void Enqueue(BufferSlot slot)
        {
            Check(native.Add(device, slot.Header));
            queued.Enqueue(slot);
        }

        private static void Check(uint code)
        {
            if (code != 0) throw new InvalidOperationException(Failed);
        }

        private sealed class BufferSlot
        {
            internal IntPtr Data, Header;
            internal bool Prepared;

            internal void Release()
            {
                if (Data != IntPtr.Zero)
                {
                    Marshal.Copy(Silence, 0, Data, BlockBytes);
                    Marshal.FreeHGlobal(Data);
                    Data = IntPtr.Zero;
                }
                if (Header != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(Header);
                    Header = IntPtr.Zero;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveInHeader
        {
            internal IntPtr Data;
            internal uint Length, Recorded;
            internal UIntPtr User;
            internal uint Flags, Loops;
            internal IntPtr Next;
            internal UIntPtr Reserved;
        }

        private sealed class WaveIn : IWaveIn
        {
            public uint Open(out IntPtr device, UIntPtr mapper, ref WaveInFormat format)
            {
                // CALLBACK_NULL: the owner polls WAVEHDR flags; no delegate can outlive the take.
                return waveInOpen(out device, mapper, ref format, IntPtr.Zero, IntPtr.Zero, 0);
            }
            public uint Prepare(IntPtr device, IntPtr header) { return waveInPrepareHeader(device, header, HeaderSize); }
            public uint Add(IntPtr device, IntPtr header) { return waveInAddBuffer(device, header, HeaderSize); }
            public uint Start(IntPtr device) { return waveInStart(device); }
            public uint Reset(IntPtr device) { return waveInReset(device); }
            public uint Unprepare(IntPtr device, IntPtr header) { return waveInUnprepareHeader(device, header, HeaderSize); }
            public uint Close(IntPtr device) { return waveInClose(device); }

            [DllImport("winmm.dll", ExactSpelling = true)]
            private static extern uint waveInOpen(out IntPtr device, UIntPtr id, ref WaveInFormat format,
                IntPtr callback, IntPtr instance, uint flags);
            [DllImport("winmm.dll", ExactSpelling = true)] private static extern uint waveInPrepareHeader(IntPtr device, IntPtr header, int size);
            [DllImport("winmm.dll", ExactSpelling = true)] private static extern uint waveInAddBuffer(IntPtr device, IntPtr header, int size);
            [DllImport("winmm.dll", ExactSpelling = true)] private static extern uint waveInStart(IntPtr device);
            [DllImport("winmm.dll", ExactSpelling = true)] private static extern uint waveInReset(IntPtr device);
            [DllImport("winmm.dll", ExactSpelling = true)] private static extern uint waveInUnprepareHeader(IntPtr device, IntPtr header, int size);
            [DllImport("winmm.dll", ExactSpelling = true)] private static extern uint waveInClose(IntPtr device);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    internal struct WaveInFormat
    {
        internal ushort Tag, Channels;
        internal uint SamplesPerSecond, BytesPerSecond;
        internal ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    internal interface IWaveIn
    {
        uint Open(out IntPtr device, UIntPtr mapper, ref WaveInFormat format);
        uint Prepare(IntPtr device, IntPtr header);
        uint Add(IntPtr device, IntPtr header);
        uint Start(IntPtr device);
        uint Reset(IntPtr device);
        uint Unprepare(IntPtr device, IntPtr header);
        uint Close(IntPtr device);
    }
}
