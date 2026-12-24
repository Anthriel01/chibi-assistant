using System;
using System.Collections.Generic;
using System.Threading;

namespace Chibi
{
    // One capture producer, one recognition worker. The driver can reuse its buffer
    // as soon as Write returns. Only the consumer may return a frame for reuse.
    internal sealed class AudioFrameQueue
    {
        readonly Queue<byte[]> pending = new Queue<byte[]>();
        readonly Stack<byte[]> spare = new Stack<byte[]>(8);
        readonly int limit;
        bool stopped, overflow, canFinish, finish;

        internal AudioFrameQueue(int limit) { this.limit = limit; }
        internal int PendingCount { get { lock (pending) return pending.Count; } }

        internal void Write(byte[] source, int length)
        {
            if (source == null || length <= 0 || length > source.Length) return;
            lock (pending)
            {
                if (stopped || finish || overflow) return;
                if (pending.Count >= limit)
                {
                    // Never turn a gap in a spoken command into a plausible partial draft.
                    overflow = true;
                    return;
                }
                byte[] copy = spare.Count > 0 ? spare.Pop() : null;
                if (copy == null || copy.Length != length) copy = new byte[length];
                Buffer.BlockCopy(source, 0, copy, 0, length);
                pending.Enqueue(copy);
                Monitor.Pulse(pending);
            }
        }

        internal void SpeechStarted()
        {
            lock (pending) canFinish = true;
        }

        internal void DiscardNoise()
        {
            lock (pending) canFinish = false;
        }

        // Freeze the input boundary at the click, even if recognition is catching up.
        internal bool Finish()
        {
            lock (pending)
            {
                if (!canFinish || stopped || finish || overflow) return false;
                finish = true;
                Monitor.Pulse(pending);
                return true;
            }
        }

        // A final empty frame signals a finish during silence, without waiting for the device.
        static readonly byte[] End = new byte[0];
        internal bool Read(out byte[] frame, out bool last, int timeout)
        {
            lock (pending)
            {
                frame = null;
                last = false;
                if (!stopped && pending.Count == 0 && !finish) Monitor.Wait(pending, timeout);
                if (stopped) return false;
                if (overflow) throw new VoiceException("Ses işleme yetişemedi. Kayıt eksik kaldığı için taslak oluşturulmadı.");
                if (pending.Count == 0 && !finish) return false;
                frame = pending.Count == 0 ? End : pending.Dequeue();
                last = finish && pending.Count == 0;
                return true;
            }
        }

        internal void Return(byte[] frame)
        {
            if (frame == null || frame.Length == 0) return;
            Array.Clear(frame, 0, frame.Length);
            lock (pending)
                if (!stopped && spare.Count < 8 && frame.Length == WaveInCapture.FrameBytes)
                    spare.Push(frame);
        }

        internal void Clear()
        {
            lock (pending)
            {
                while (pending.Count > 0)
                {
                    byte[] item = pending.Dequeue();
                    Array.Clear(item, 0, item.Length);
                }
            }
        }

        internal void Stop()
        {
            lock (pending)
            {
                stopped = true;
                Monitor.Pulse(pending);
            }
        }
    }
}
