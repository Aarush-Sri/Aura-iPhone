using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace DesktopBot
{
    internal static class WinMmNative
    {
        public const int WAVE_MAPPER = -1;
        public const ushort WAVE_FORMAT_PCM = 1;
        public const uint CALLBACK_EVENT = 0x00050000;
        public const uint WHDR_DONE = 0x00000001;
        public const uint WHDR_PREPARED = 0x00000002;

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        public struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [DllImport("winmm.dll")]
        public static extern int waveInOpen(out IntPtr hWaveIn, int uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
        [DllImport("winmm.dll")]
        public static extern int waveInPrepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);
        [DllImport("winmm.dll")]
        public static extern int waveInUnprepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);
        [DllImport("winmm.dll")]
        public static extern int waveInAddBuffer(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);
        [DllImport("winmm.dll")]
        public static extern int waveInStart(IntPtr hWaveIn);
        [DllImport("winmm.dll")]
        public static extern int waveInStop(IntPtr hWaveIn);
        [DllImport("winmm.dll")]
        public static extern int waveInReset(IntPtr hWaveIn);
        [DllImport("winmm.dll")]
        public static extern int waveInClose(IntPtr hWaveIn);

        [DllImport("winmm.dll")]
        public static extern int waveOutOpen(out IntPtr hWaveOut, int uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
        [DllImport("winmm.dll")]
        public static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
        [DllImport("winmm.dll")]
        public static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
        [DllImport("winmm.dll")]
        public static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
        [DllImport("winmm.dll")]
        public static extern int waveOutReset(IntPtr hWaveOut);
        [DllImport("winmm.dll")]
        public static extern int waveOutClose(IntPtr hWaveOut);

        public static WAVEFORMATEX CreatePcmFormat(int sampleRate, ushort channels, ushort bitsPerSample)
        {
            ushort blockAlign = (ushort)(channels * (bitsPerSample / 8));
            return new WAVEFORMATEX
            {
                wFormatTag = WAVE_FORMAT_PCM,
                nChannels = channels,
                nSamplesPerSec = (uint)sampleRate,
                nAvgBytesPerSec = (uint)(sampleRate * blockAlign),
                nBlockAlign = blockAlign,
                wBitsPerSample = bitsPerSample,
                cbSize = 0
            };
        }

        public static int ComputeLevelPercent16Bit(byte[] pcm, int length)
        {
            int samples = length / 2;
            if (samples <= 0) return 0;

            double sumSq = 0.0;
            for (int i = 0; i + 1 < length; i += 2)
            {
                short s = (short)(pcm[i] | (pcm[i + 1] << 8));
                double norm = s / 32768.0;
                sumSq += norm * norm;
            }
            double rms = Math.Sqrt(sumSq / samples);
            // Boost quiet laptop mics slightly for lively reactive bars
            int pct = (int)Math.Round(rms * 320.0);
            if (pct < 0) return 0;
            if (pct > 100) return 100;
            return pct;
        }
    }

    public sealed class PcmMicStreamer : IDisposable
    {
        public const int SampleRate = 16000;
        private const int BufferCount = 6;
        private const int BufferBytes = 1280; // 40ms @ 16kHz mono 16-bit PCM

        private readonly object _lock = new object();
        private IntPtr _hWaveIn = IntPtr.Zero;
        private AutoResetEvent _event;
        private Thread _worker;
        private volatile bool _running;
        private volatile bool _disposed;

        private IntPtr[] _hdrPtrs;
        private IntPtr[] _dataPtrs;

        public event Action<byte[]> ChunkReady;
        public event Action<int> AudioLevelChanged;

        public bool IsRunning { get { return _running; } }

        public bool Start(out string errorMessage)
        {
            errorMessage = null;
            lock (_lock)
            {
                if (_disposed)
                {
                    errorMessage = "Mic streamer is disposed.";
                    return false;
                }
                if (_running) return true;

                try
                {
                    _event = new AutoResetEvent(false);
                    WinMmNative.WAVEFORMATEX fmt = WinMmNative.CreatePcmFormat(SampleRate, 1, 16);
                    int rc = WinMmNative.waveInOpen(
                        out _hWaveIn,
                        WinMmNative.WAVE_MAPPER,
                        ref fmt,
                        _event.SafeWaitHandle.DangerousGetHandle(),
                        IntPtr.Zero,
                        WinMmNative.CALLBACK_EVENT);

                    if (rc != 0 || _hWaveIn == IntPtr.Zero)
                    {
                        CleanupUnlocked();
                        errorMessage = "Microphone unavailable (WinMM error " + rc + ").";
                        return false;
                    }

                    int hdrSize = Marshal.SizeOf(typeof(WinMmNative.WAVEHDR));
                    _hdrPtrs = new IntPtr[BufferCount];
                    _dataPtrs = new IntPtr[BufferCount];

                    for (int i = 0; i < BufferCount; i++)
                    {
                        _dataPtrs[i] = Marshal.AllocHGlobal(BufferBytes);
                        _hdrPtrs[i] = Marshal.AllocHGlobal(hdrSize);
                        WinMmNative.WAVEHDR hdr = new WinMmNative.WAVEHDR
                        {
                            lpData = _dataPtrs[i],
                            dwBufferLength = (uint)BufferBytes
                        };
                        Marshal.StructureToPtr(hdr, _hdrPtrs[i], false);
                        WinMmNative.waveInPrepareHeader(_hWaveIn, _hdrPtrs[i], hdrSize);
                        WinMmNative.waveInAddBuffer(_hWaveIn, _hdrPtrs[i], hdrSize);
                    }

                    _running = true;
                    _worker = new Thread(CaptureLoop)
                    {
                        IsBackground = true,
                        Name = "AuraMicCapture"
                    };
                    _worker.Start();

                    rc = WinMmNative.waveInStart(_hWaveIn);
                    if (rc != 0)
                    {
                        StopUnlocked();
                        errorMessage = "Failed to start microphone capture (error " + rc + ").";
                        return false;
                    }

                    return true;
                }
                catch (Exception ex)
                {
                    StopUnlocked();
                    errorMessage = "Microphone error: " + ex.Message;
                    return false;
                }
            }
        }

        private void CaptureLoop()
        {
            int hdrSize = Marshal.SizeOf(typeof(WinMmNative.WAVEHDR));
            int nextIdx = 0;
            while (_running)
            {
                if (_event != null)
                {
                    _event.WaitOne(80);
                }
                if (!_running) break;

                for (int checkedCount = 0; checkedCount < BufferCount; checkedCount++)
                {
                    if (!_running) break;
                    int idx = (nextIdx + checkedCount) % BufferCount;
                    IntPtr hdrPtr = _hdrPtrs != null ? _hdrPtrs[idx] : IntPtr.Zero;
                    if (hdrPtr == IntPtr.Zero) continue;

                    WinMmNative.WAVEHDR hdr = (WinMmNative.WAVEHDR)Marshal.PtrToStructure(hdrPtr, typeof(WinMmNative.WAVEHDR));
                    if ((hdr.dwFlags & WinMmNative.WHDR_DONE) == 0) continue;

                    int recorded = (int)hdr.dwBytesRecorded;
                    if (recorded > 0)
                    {
                        byte[] chunk = new byte[recorded];
                        Marshal.Copy(hdr.lpData, chunk, 0, recorded);

                        if (AudioLevelChanged != null)
                        {
                            AudioLevelChanged(WinMmNative.ComputeLevelPercent16Bit(chunk, recorded));
                        }
                        if (ChunkReady != null)
                        {
                            ChunkReady(chunk);
                        }
                    }

                    if (_running && _hWaveIn != IntPtr.Zero)
                    {
                        hdr.dwBytesRecorded = 0;
                        hdr.dwFlags &= ~WinMmNative.WHDR_DONE;
                        Marshal.StructureToPtr(hdr, hdrPtr, false);
                        WinMmNative.waveInAddBuffer(_hWaveIn, hdrPtr, hdrSize);
                    }

                    nextIdx = (idx + 1) % BufferCount;
                }
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                StopUnlocked();
            }
        }

        private void StopUnlocked()
        {
            if (!_running && _hWaveIn == IntPtr.Zero) return;
            _running = false;
            if (_event != null)
            {
                try { _event.Set(); } catch { }
            }
            if (_hWaveIn != IntPtr.Zero)
            {
                try { WinMmNative.waveInStop(_hWaveIn); } catch { }
                try { WinMmNative.waveInReset(_hWaveIn); } catch { }
            }
            if (_worker != null && _worker != Thread.CurrentThread)
            {
                try { _worker.Join(250); } catch { }
                _worker = null;
            }
            CleanupUnlocked();
        }

        private void CleanupUnlocked()
        {
            int hdrSize = Marshal.SizeOf(typeof(WinMmNative.WAVEHDR));
            if (_hWaveIn != IntPtr.Zero)
            {
                if (_hdrPtrs != null)
                {
                    for (int i = 0; i < _hdrPtrs.Length; i++)
                    {
                        if (_hdrPtrs[i] != IntPtr.Zero)
                        {
                            try { WinMmNative.waveInUnprepareHeader(_hWaveIn, _hdrPtrs[i], hdrSize); } catch { }
                            Marshal.FreeHGlobal(_hdrPtrs[i]);
                            _hdrPtrs[i] = IntPtr.Zero;
                        }
                    }
                }
                try { WinMmNative.waveInClose(_hWaveIn); } catch { }
                _hWaveIn = IntPtr.Zero;
            }
            if (_dataPtrs != null)
            {
                for (int i = 0; i < _dataPtrs.Length; i++)
                {
                    if (_dataPtrs[i] != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(_dataPtrs[i]);
                        _dataPtrs[i] = IntPtr.Zero;
                    }
                }
                _dataPtrs = null;
            }
            _hdrPtrs = null;
            if (_event != null)
            {
                _event.Dispose();
                _event = null;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                StopUnlocked();
            }
        }
    }

    public sealed class PcmAudioPlayer : IDisposable
    {
        public const int SampleRate = 24000;

        private sealed class ActiveBuffer
        {
            public IntPtr HeaderPtr;
            public IntPtr DataPtr;
        }

        private readonly object _lock = new object();
        private readonly Queue<byte[]> _pending = new Queue<byte[]>();
        private readonly List<ActiveBuffer> _active = new List<ActiveBuffer>();

        private IntPtr _hWaveOut = IntPtr.Zero;
        private AutoResetEvent _event;
        private Thread _worker;
        private volatile bool _running;
        private volatile bool _disposed;
        private bool _wasPlaying;

        public event Action PlaybackIdle;
        public event Action<string> PlaybackError;

        public bool IsPlaying
        {
            get
            {
                lock (_lock)
                {
                    return _pending.Count > 0 || _active.Count > 0;
                }
            }
        }

        public void Enqueue(byte[] pcmBytes)
        {
            if (pcmBytes == null || pcmBytes.Length < 2) return;
            lock (_lock)
            {
                if (_disposed) return;
                if (!EnsureOpenUnlocked()) return;
                _pending.Enqueue(pcmBytes);
                _wasPlaying = true;
                if (_event != null)
                {
                    try { _event.Set(); } catch { }
                }
            }
        }

        public void Flush()
        {
            lock (_lock)
            {
                _pending.Clear();
                _wasPlaying = false;
                if (_hWaveOut != IntPtr.Zero)
                {
                    try { WinMmNative.waveOutReset(_hWaveOut); } catch { }
                }
                ReclaimCompletedUnlocked(true);
            }
        }

        private bool EnsureOpenUnlocked()
        {
            if (_hWaveOut != IntPtr.Zero && _running) return true;
            try
            {
                _event = new AutoResetEvent(false);
                WinMmNative.WAVEFORMATEX fmt = WinMmNative.CreatePcmFormat(SampleRate, 1, 16);
                int rc = WinMmNative.waveOutOpen(
                    out _hWaveOut,
                    WinMmNative.WAVE_MAPPER,
                    ref fmt,
                    _event.SafeWaitHandle.DangerousGetHandle(),
                    IntPtr.Zero,
                    WinMmNative.CALLBACK_EVENT);

                if (rc != 0 || _hWaveOut == IntPtr.Zero)
                {
                    if (_event != null) { _event.Dispose(); _event = null; }
                    if (PlaybackError != null) PlaybackError("Speaker unavailable (WinMM error " + rc + ").");
                    return false;
                }

                _running = true;
                _worker = new Thread(PlaybackLoop)
                {
                    IsBackground = true,
                    Name = "AuraAudioPlayback"
                };
                _worker.Start();
                return true;
            }
            catch (Exception ex)
            {
                if (PlaybackError != null) PlaybackError("Audio output error: " + ex.Message);
                return false;
            }
        }

        private void PlaybackLoop()
        {
            int hdrSize = Marshal.SizeOf(typeof(WinMmNative.WAVEHDR));
            while (_running)
            {
                bool fireIdle = false;
                lock (_lock)
                {
                    if (!_running) break;

                    ReclaimCompletedUnlocked(false);

                    while (_pending.Count > 0 && _active.Count < 48 && _hWaveOut != IntPtr.Zero)
                    {
                        byte[] pcm = _pending.Dequeue();
                        int len = pcm.Length - (pcm.Length % 2); // ensure 16-bit frame alignment
                        if (len <= 0) continue;

                        IntPtr dataPtr = Marshal.AllocHGlobal(len);
                        Marshal.Copy(pcm, 0, dataPtr, len);

                        IntPtr hdrPtr = Marshal.AllocHGlobal(hdrSize);
                        WinMmNative.WAVEHDR hdr = new WinMmNative.WAVEHDR
                        {
                            lpData = dataPtr,
                            dwBufferLength = (uint)len
                        };
                        Marshal.StructureToPtr(hdr, hdrPtr, false);

                        if (WinMmNative.waveOutPrepareHeader(_hWaveOut, hdrPtr, hdrSize) == 0 &&
                            WinMmNative.waveOutWrite(_hWaveOut, hdrPtr, hdrSize) == 0)
                        {
                            _active.Add(new ActiveBuffer { HeaderPtr = hdrPtr, DataPtr = dataPtr });
                        }
                        else
                        {
                            Marshal.FreeHGlobal(hdrPtr);
                            Marshal.FreeHGlobal(dataPtr);
                        }
                    }

                    if (_wasPlaying && _pending.Count == 0 && _active.Count == 0)
                    {
                        _wasPlaying = false;
                        fireIdle = true;
                    }
                }

                if (fireIdle && PlaybackIdle != null)
                {
                    PlaybackIdle();
                }

                if (_running && _event != null)
                {
                    _event.WaitOne(120);
                }
            }
        }

        private void ReclaimCompletedUnlocked(bool forceAll)
        {
            if (_active.Count == 0) return;
            int hdrSize = Marshal.SizeOf(typeof(WinMmNative.WAVEHDR));

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                ActiveBuffer buf = _active[i];
                bool done = forceAll;
                if (!done)
                {
                    WinMmNative.WAVEHDR hdr = (WinMmNative.WAVEHDR)Marshal.PtrToStructure(buf.HeaderPtr, typeof(WinMmNative.WAVEHDR));
                    done = (hdr.dwFlags & WinMmNative.WHDR_DONE) != 0;
                }
                if (done)
                {
                    if (_hWaveOut != IntPtr.Zero)
                    {
                        try { WinMmNative.waveOutUnprepareHeader(_hWaveOut, buf.HeaderPtr, hdrSize); } catch { }
                    }
                    Marshal.FreeHGlobal(buf.HeaderPtr);
                    Marshal.FreeHGlobal(buf.DataPtr);
                    _active.RemoveAt(i);
                }
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                _running = false;
                _pending.Clear();
                if (_event != null)
                {
                    try { _event.Set(); } catch { }
                }
                if (_hWaveOut != IntPtr.Zero)
                {
                    try { WinMmNative.waveOutReset(_hWaveOut); } catch { }
                }
            }
            if (_worker != null && _worker != Thread.CurrentThread)
            {
                try { _worker.Join(300); } catch { }
                _worker = null;
            }
            lock (_lock)
            {
                ReclaimCompletedUnlocked(true);
                if (_hWaveOut != IntPtr.Zero)
                {
                    try { WinMmNative.waveOutClose(_hWaveOut); } catch { }
                    _hWaveOut = IntPtr.Zero;
                }
                if (_event != null)
                {
                    _event.Dispose();
                    _event = null;
                }
            }
        }
    }
}
