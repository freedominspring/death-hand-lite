using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed class NativeVoiceChat : IDisposable
    {
        private const int WaveMapper = -1;
        private const int CallbackFunction = 0x00030000;
        private const int WimData = 0x3C0;
        private const int VoiceSampleRate = 8000;
        private const short VoiceBitsPerSample = 16;
        private const short VoiceChannels = 1;
        private const int BufferMs = 180;
        private const int BufferBytes = VoiceSampleRate * VoiceChannels * (VoiceBitsPerSample / 8) * BufferMs / 1000;
        private const int MaxPlaybackBuffers = 18;

        private readonly object sync = new object();
        private readonly List<CaptureBuffer> captureBuffers = new List<CaptureBuffer>();
        private readonly List<PlaybackBuffer> playbackBuffers = new List<PlaybackBuffer>();
        private readonly WaveInProc waveInCallback;
        private IntPtr waveIn = IntPtr.Zero;
        private IntPtr waveOut = IntPtr.Zero;
        private bool capturing;
        private bool disposed;
        private int playbackGain = 1000;
        private int appliedPlaybackGain = 1000;

        public event Action<byte[]> ChunkCaptured;
        public string LastError = "";

        public bool Capturing
        {
            get { lock (sync) return capturing; }
        }

        public NativeVoiceChat()
        {
            waveInCallback = OnWaveIn;
        }

        public void SetPlaybackMix(int master, int voice)
        {
            Interlocked.Exchange(ref playbackGain, ReleaseAudioMix.Gain(ReleaseAudioMix.Pack(master, 1000, voice), true));
        }

        public void SetCaptureActive(bool active)
        {
            lock (sync)
            {
                if (disposed || capturing == active) return;
                if (active) StartCaptureLocked();
                else StopCaptureLocked();
            }
        }

        public void Play(byte[] pcm)
        {
            if (!NetworkMessageLimits.IsVoicePcm(pcm)) return;
            lock (sync)
            {
                if (disposed) return;
                CleanupPlaybackLocked(false);
                int gain = ApplyPlaybackMixLocked();
                if (gain == 0) return;
                if (waveOut == IntPtr.Zero)
                {
                    WaveFormat format = VoiceFormat();
                    int rc = waveOutOpen(out waveOut, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0);
                    if (rc != 0)
                    {
                        LastError = "Voice playback unavailable.";
                        waveOut = IntPtr.Zero;
                        return;
                    }
                }

                while (playbackBuffers.Count >= MaxPlaybackBuffers)
                {
                    ReleasePlaybackBufferLocked(playbackBuffers[0], true);
                    playbackBuffers.RemoveAt(0);
                }

                PlaybackBuffer buffer = new PlaybackBuffer(pcm, gain);
                Marshal.StructureToPtr(buffer.Header, buffer.HeaderPtr, false);
                if (waveOutPrepareHeader(waveOut, buffer.HeaderPtr, Marshal.SizeOf(typeof(WaveHeader))) != 0)
                {
                    buffer.Dispose();
                    return;
                }
                if (waveOutWrite(waveOut, buffer.HeaderPtr, Marshal.SizeOf(typeof(WaveHeader))) != 0)
                {
                    waveOutUnprepareHeader(waveOut, buffer.HeaderPtr, Marshal.SizeOf(typeof(WaveHeader)));
                    buffer.Dispose();
                    return;
                }
                playbackBuffers.Add(buffer);
            }
        }

        public void Update()
        {
            lock (sync)
            {
                ApplyPlaybackMixLocked();
                CleanupPlaybackLocked(false);
            }
        }

        private int ApplyPlaybackMixLocked()
        {
            int gain = Thread.VolatileRead(ref playbackGain);
            if (gain == appliedPlaybackGain) return gain;
            appliedPlaybackGain = gain;
            // Discard old-gain packets once per change, not in capture callbacks or each frame.
            if (waveOut != IntPtr.Zero && playbackBuffers.Count != 0)
            {
                waveOutReset(waveOut);
                for (int i = playbackBuffers.Count - 1; i >= 0; i--)
                    if (ReleasePlaybackBufferLocked(playbackBuffers[i], false)) playbackBuffers.RemoveAt(i);
            }
            return gain;
        }

        private void StartCaptureLocked()
        {
            WaveFormat format = VoiceFormat();
            int rc = waveInOpen(out waveIn, WaveMapper, ref format, waveInCallback, IntPtr.Zero, CallbackFunction);
            if (rc != 0)
            {
                LastError = "Microphone unavailable.";
                waveIn = IntPtr.Zero;
                capturing = false;
                return;
            }

            captureBuffers.Clear();
            for (int i = 0; i < 4; i++)
            {
                CaptureBuffer buffer = new CaptureBuffer(BufferBytes);
                captureBuffers.Add(buffer);
                Marshal.StructureToPtr(buffer.Header, buffer.HeaderPtr, false);
                waveInPrepareHeader(waveIn, buffer.HeaderPtr, Marshal.SizeOf(typeof(WaveHeader)));
                waveInAddBuffer(waveIn, buffer.HeaderPtr, Marshal.SizeOf(typeof(WaveHeader)));
            }
            capturing = waveInStart(waveIn) == 0;
            if (!capturing)
            {
                LastError = "Microphone could not start.";
                StopCaptureLocked();
            }
        }

        private void StopCaptureLocked()
        {
            capturing = false;
            if (waveIn != IntPtr.Zero)
            {
                waveInStop(waveIn);
                waveInReset(waveIn);
                for (int i = 0; i < captureBuffers.Count; i++)
                {
                    waveInUnprepareHeader(waveIn, captureBuffers[i].HeaderPtr, Marshal.SizeOf(typeof(WaveHeader)));
                    captureBuffers[i].Dispose();
                }
                captureBuffers.Clear();
                waveInClose(waveIn);
                waveIn = IntPtr.Zero;
            }
        }

        private void OnWaveIn(IntPtr hwi, int msg, IntPtr instance, IntPtr param1, IntPtr param2)
        {
            if (msg != WimData || param1 == IntPtr.Zero) return;
            byte[] chunk = null;
            lock (sync)
            {
                if (disposed || !capturing || waveIn == IntPtr.Zero) return;
                WaveHeader header = (WaveHeader)Marshal.PtrToStructure(param1, typeof(WaveHeader));
                int count = Math.Max(0, Math.Min(header.BytesRecorded, header.BufferLength));
                if (count > 0)
                {
                    chunk = new byte[count];
                    Marshal.Copy(header.Data, chunk, 0, count);
                }
                header.BytesRecorded = 0;
                header.Flags = 0;
                Marshal.StructureToPtr(header, param1, false);
                waveInAddBuffer(waveIn, param1, Marshal.SizeOf(typeof(WaveHeader)));
            }
            if (chunk != null)
            {
                Action<byte[]> handler = ChunkCaptured;
                if (handler != null) ThreadPool.QueueUserWorkItem(_ => handler(chunk));
            }
        }

        private void CleanupPlaybackLocked(bool force)
        {
            DateTime now = DateTime.UtcNow;
            for (int i = playbackBuffers.Count - 1; i >= 0; i--)
            {
                PlaybackBuffer buffer = playbackBuffers[i];
                if (!force && buffer.ReleaseAtUtc > now) continue;
                if (ReleasePlaybackBufferLocked(buffer, force)) playbackBuffers.RemoveAt(i);
            }
        }

        private bool ReleasePlaybackBufferLocked(PlaybackBuffer buffer, bool force)
        {
            if (buffer == null) return true;
            if (waveOut != IntPtr.Zero)
            {
                if (force) waveOutReset(waveOut);
                int rc = waveOutUnprepareHeader(waveOut, buffer.HeaderPtr, Marshal.SizeOf(typeof(WaveHeader)));
                if (rc != 0 && !force) return false;
            }
            buffer.Dispose();
            return true;
        }

        private static WaveFormat VoiceFormat()
        {
            return new WaveFormat
            {
                FormatTag = 1,
                Channels = VoiceChannels,
                SamplesPerSecond = VoiceSampleRate,
                AverageBytesPerSecond = VoiceSampleRate * VoiceChannels * (VoiceBitsPerSample / 8),
                BlockAlign = (short)(VoiceChannels * (VoiceBitsPerSample / 8)),
                BitsPerSample = VoiceBitsPerSample,
                Size = 0
            };
        }

        public void Dispose()
        {
            lock (sync)
            {
                disposed = true;
                StopCaptureLocked();
                CleanupPlaybackLocked(true);
                if (waveOut != IntPtr.Zero)
                {
                    waveOutClose(waveOut);
                    waveOut = IntPtr.Zero;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveFormat
        {
            public short FormatTag;
            public short Channels;
            public int SamplesPerSecond;
            public int AverageBytesPerSecond;
            public short BlockAlign;
            public short BitsPerSample;
            public short Size;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public int BufferLength;
            public int BytesRecorded;
            public IntPtr User;
            public int Flags;
            public int Loops;
            public IntPtr Next;
            public IntPtr Reserved;
        }

        private sealed class CaptureBuffer : IDisposable
        {
            public readonly IntPtr DataPtr;
            public readonly IntPtr HeaderPtr;
            public WaveHeader Header;

            public CaptureBuffer(int bytes)
            {
                DataPtr = Marshal.AllocHGlobal(bytes);
                HeaderPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WaveHeader)));
                Header = new WaveHeader { Data = DataPtr, BufferLength = bytes };
            }

            public void Dispose()
            {
                if (HeaderPtr != IntPtr.Zero) Marshal.FreeHGlobal(HeaderPtr);
                if (DataPtr != IntPtr.Zero) Marshal.FreeHGlobal(DataPtr);
            }
        }

        private sealed class PlaybackBuffer : IDisposable
        {
            public readonly IntPtr DataPtr;
            public readonly IntPtr HeaderPtr;
            public readonly DateTime ReleaseAtUtc;
            public WaveHeader Header;

            public PlaybackBuffer(byte[] pcm, int gain)
            {
                DataPtr = Marshal.AllocHGlobal(pcm.Length);
                if (gain == 1000) Marshal.Copy(pcm, 0, DataPtr, pcm.Length);
                else
                    for (int offset = 0; offset + 1 < pcm.Length; offset += 2)
                        Marshal.WriteInt16(DataPtr, offset, ReleaseAudioMix.ScalePcm16(pcm, offset, gain));
                HeaderPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WaveHeader)));
                Header = new WaveHeader { Data = DataPtr, BufferLength = pcm.Length };
                ReleaseAtUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(360, pcm.Length / 16 + 260));
            }

            public void Dispose()
            {
                if (HeaderPtr != IntPtr.Zero) Marshal.FreeHGlobal(HeaderPtr);
                if (DataPtr != IntPtr.Zero) Marshal.FreeHGlobal(DataPtr);
            }
        }

        private delegate void WaveInProc(IntPtr hwi, int msg, IntPtr instance, IntPtr param1, IntPtr param2);

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(out IntPtr waveIn, int deviceId, ref WaveFormat format, WaveInProc callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr waveIn, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr waveIn, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr waveIn);
        [DllImport("winmm.dll")]
        private static extern int waveInStop(IntPtr waveIn);
        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr waveIn);
        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr waveIn, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr waveIn);

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr waveOut, int deviceId, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr waveOut, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr waveOut, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr waveOut, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr waveOut);
        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr waveOut);
    }
}
