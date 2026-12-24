using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Chibi
{
    /// <summary>
    /// Abstraction over 16 kHz, 16-bit signed PCM, mono audio input so VoiceSession
    /// can be tested deterministically without a live microphone.
    /// </summary>
    internal interface IAudioCapture : IDisposable
    {
        // Borrowed until onFrame returns. Copy any bytes needed past that point.
        void Start(Action<byte[], int> onFrame);
        void Stop();
    }

    /// <summary>
    /// Offline Windows winmm waveIn microphone capture (16 kHz, 16-bit PCM, mono, 40 ms frames).
    /// Uses CALLBACK_EVENT + a dedicated reader thread so winmm callbacks never deadlock on close.
    /// Raw audio is kept strictly in transient RAM buffers and never written to disk.
    /// </summary>
    internal sealed class WaveInCapture : IAudioCapture
    {
        public const int SampleRate = 16000;
        public const int BitsPerSample = 16;
        public const int Channels = 1;
        public const int FrameDurationMs = 40;
        public const int FrameBytes = (SampleRate * (BitsPerSample / 8) * Channels * FrameDurationMs) / 1000; // 1280 bytes

        private const int BufferCount = 6;
        private const uint WaveMapper = 0xFFFFFFFF;
        private const uint CallbackEvent = 0x00050000;
        private const ushort WaveFormatPcm = 1;
        private const uint WhdrDone = 0x00000001;
        private const uint WhdrPrepared = 0x00000002;
        private const int MmsyserrNoError = 0;

        private readonly object sync = new object();
        private IntPtr hWaveIn = IntPtr.Zero;
        private AutoResetEvent bufferEvent;
        private Thread readerThread;
        private volatile bool stopping;
        private bool disposed;

        private byte[][] buffers;
        private GCHandle[] dataPins;
        private IntPtr[] headerPtrs;
        private Action<byte[], int> frameCallback;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WAVEFORMATEX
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
        private struct WAVEHDR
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
        private static extern uint waveInGetNumDevs();

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(
            out IntPtr phwi,
            uint uDeviceID,
            ref WAVEFORMATEX pwfx,
            IntPtr dwCallback,
            IntPtr dwInstance,
            uint fdwOpen);

        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr hwi);

        public void Start(Action<byte[], int> onFrame)
        {
            if (onFrame == null)
                throw new ArgumentNullException("onFrame");

            lock (sync)
            {
                if (disposed)
                    throw new ObjectDisposedException("WaveInCapture");
                if (hWaveIn != IntPtr.Zero)
                    throw new InvalidOperationException("WaveInCapture already started.");

                if (waveInGetNumDevs() == 0)
                    throw new VoiceException("Mikrofon bulunamadı.");

                stopping = false;
                frameCallback = onFrame;
                bufferEvent = new AutoResetEvent(false);

                WAVEFORMATEX format = new WAVEFORMATEX();
                format.wFormatTag = WaveFormatPcm;
                format.nChannels = Channels;
                format.nSamplesPerSec = SampleRate;
                format.wBitsPerSample = BitsPerSample;
                format.nBlockAlign = (ushort)(Channels * (BitsPerSample / 8));
                format.nAvgBytesPerSec = (uint)(SampleRate * format.nBlockAlign);
                format.cbSize = 0;

                IntPtr eventHandle = bufferEvent.SafeWaitHandle.DangerousGetHandle();
                int openResult = waveInOpen(out hWaveIn, WaveMapper, ref format, eventHandle, IntPtr.Zero, CallbackEvent);
                if (openResult != MmsyserrNoError || hWaveIn == IntPtr.Zero)
                {
                    CleanupLocked();
                    throw new VoiceException("Mikrofon açılamadı (winmm hata kodu: " + openResult + ").");
                }

                try
                {
                    int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
                    buffers = new byte[BufferCount][];
                    dataPins = new GCHandle[BufferCount];
                    headerPtrs = new IntPtr[BufferCount];

                    for (int i = 0; i < BufferCount; i++)
                    {
                        buffers[i] = new byte[FrameBytes];
                        dataPins[i] = GCHandle.Alloc(buffers[i], GCHandleType.Pinned);
                        headerPtrs[i] = Marshal.AllocHGlobal(headerSize);

                        WAVEHDR hdr = new WAVEHDR();
                        hdr.lpData = dataPins[i].AddrOfPinnedObject();
                        hdr.dwBufferLength = (uint)FrameBytes;
                        hdr.dwBytesRecorded = 0;
                        hdr.dwUser = (IntPtr)i;
                        hdr.dwFlags = 0;
                        hdr.dwLoops = 0;
                        hdr.lpNext = IntPtr.Zero;
                        hdr.reserved = IntPtr.Zero;
                        Marshal.StructureToPtr(hdr, headerPtrs[i], false);

                        int prep = waveInPrepareHeader(hWaveIn, headerPtrs[i], (uint)headerSize);
                        if (prep != MmsyserrNoError)
                            throw new VoiceException("Mikrofon arabelleği hazırlanamadı (kod: " + prep + ").");

                        int add = waveInAddBuffer(hWaveIn, headerPtrs[i], (uint)headerSize);
                        if (add != MmsyserrNoError)
                            throw new VoiceException("Mikrofon arabelleği eklenemedi (kod: " + add + ").");
                    }

                    int startResult = waveInStart(hWaveIn);
                    if (startResult != MmsyserrNoError)
                        throw new VoiceException("Mikrofon kaydı başlatılamadı (kod: " + startResult + ").");

                    readerThread = new Thread(ReadLoop);
                    readerThread.Name = "ChibiWaveInReader";
                    readerThread.IsBackground = true;
                    readerThread.Start();
                }
                catch
                {
                    stopping = true;
                    CleanupLocked();
                    throw;
                }
            }
        }

        private void ReadLoop()
        {
            int nextBuffer=0;
            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
            while (!stopping)
            {
                AutoResetEvent ev = bufferEvent;
                if (ev == null)
                    break;

                ev.WaitOne(200);
                if (stopping)
                    break;

                IntPtr handle = hWaveIn;
                if (handle == IntPtr.Zero || headerPtrs == null)
                    break;

                for (int count=0; count<BufferCount; count++)
                {
                    int i=nextBuffer;
                    if (stopping)
                        break;

                    IntPtr hdrPtr = headerPtrs[i];
                    if (hdrPtr == IntPtr.Zero)
                        continue;

                    WAVEHDR hdr = (WAVEHDR)Marshal.PtrToStructure(hdrPtr, typeof(WAVEHDR));
                    if ((hdr.dwFlags & WhdrDone) == 0) break;
                    nextBuffer=(i+1)%BufferCount;

                    int recorded = (int)hdr.dwBytesRecorded;
                    if (recorded > 0 && recorded <= buffers[i].Length && !stopping)
                    {
                        Action<byte[], int> cb = frameCallback;
                        if (cb != null)
                        {
                            try
                            {
                                cb(buffers[i], recorded);
                            }
                            catch (Exception)
                            {
                                // Keep audio reader loop alive; consumer handles its own errors.
                            }
                        }
                        Array.Clear(buffers[i], 0, recorded);
                    }

                    if (!stopping)
                    {
                        hdr.dwBytesRecorded = 0;
                        hdr.dwFlags &= ~WhdrDone;
                        Marshal.StructureToPtr(hdr, hdrPtr, false);
                        if(waveInAddBuffer(handle, hdrPtr, (uint)headerSize)!=0) return;
                    }
                }
            }
        }

        public void Stop()
        {
            Thread threadToJoin;
            IntPtr handleToReset;

            lock (sync)
            {
                stopping = true;
                threadToJoin = readerThread;
                handleToReset = hWaveIn;
                if (bufferEvent != null)
                {
                    try { bufferEvent.Set(); }
                    catch (ObjectDisposedException) { }
                }
            }

            if (handleToReset != IntPtr.Zero)
            {
                waveInReset(handleToReset);
            }

            if (threadToJoin != null && threadToJoin != Thread.CurrentThread)
            {
                threadToJoin.Join(1500);
            }

            lock (sync)
            {
                readerThread = null;
                CleanupLocked();
            }
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed)
                    return;
                disposed = true;
            }
            Stop();
        }

        private void CleanupLocked()
        {
            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));

            if (hWaveIn != IntPtr.Zero)
            {
                waveInReset(hWaveIn);

                if (headerPtrs != null)
                {
                    for (int i = 0; i < headerPtrs.Length; i++)
                    {
                        if (headerPtrs[i] != IntPtr.Zero)
                        {
                            WAVEHDR hdr = (WAVEHDR)Marshal.PtrToStructure(headerPtrs[i], typeof(WAVEHDR));
                            if ((hdr.dwFlags & WhdrPrepared) != 0)
                            {
                                waveInUnprepareHeader(hWaveIn, headerPtrs[i], (uint)headerSize);
                            }
                            Marshal.FreeHGlobal(headerPtrs[i]);
                            headerPtrs[i] = IntPtr.Zero;
                        }
                    }
                }

                waveInClose(hWaveIn);
                hWaveIn = IntPtr.Zero;
            }
            else if (headerPtrs != null)
            {
                for (int i = 0; i < headerPtrs.Length; i++)
                {
                    if (headerPtrs[i] != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(headerPtrs[i]);
                        headerPtrs[i] = IntPtr.Zero;
                    }
                }
            }

            headerPtrs = null;

            if (dataPins != null)
            {
                for (int i = 0; i < dataPins.Length; i++)
                {
                    if (dataPins[i].IsAllocated)
                        dataPins[i].Free();
                }
                dataPins = null;
            }

            if (buffers != null)
            {
                for (int i = 0; i < buffers.Length; i++)
                {
                    if (buffers[i] != null)
                        Array.Clear(buffers[i], 0, buffers[i].Length);
                }
                buffers = null;
            }

            if (bufferEvent != null)
            {
                bufferEvent.Dispose();
                bufferEvent = null;
            }

            frameCallback = null;
        }
    }
}
