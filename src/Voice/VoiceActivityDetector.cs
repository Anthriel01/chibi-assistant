using System;
using System.Collections.Generic;

namespace Chibi
{
    /// <summary>
    /// Output of processing a single PCM16 frame through the energy/adaptive-noise-floor VAD.
    /// </summary>
    internal struct VadResult
    {
        public bool IsSpeechFrame;
        public bool IsActive;
        public bool JustStarted;
        public bool JustEnded;
        public double Rms;
        public double Threshold;
    }

    /// <summary>
    /// Lightweight energy + adaptive background noise-floor VAD for 16 kHz PCM16 mono frames.
    /// Gates Vosk inference during idle silence so background warm listening uses negligible CPU.
    /// Keeps a small in-memory pre-roll ring so speech onset syllables are not clipped.
    /// </summary>
    internal sealed class VoiceActivityDetector
    {
        private readonly double minSpeechRms;
        private readonly double noiseMultiplier;
        private readonly double maxNoiseFloor;
        private readonly int hangoverFrames;
        private readonly int preRollCapacity;

        private readonly Queue<byte[]> preRoll;
        private double noiseFloor;
        private int energyFrames;
        private double low,high;
        private int hangoverRemaining;
        private bool wasActive;

        public VoiceActivityDetector()
            : this(320.0, 2.6, 1200.0, 8, 8)
        {
        }

        public VoiceActivityDetector(
            double minSpeechRms,
            double noiseMultiplier,
            double maxNoiseFloor,
            int hangoverFrames,
            int preRollCapacity)
        {
            this.minSpeechRms = minSpeechRms;
            this.noiseMultiplier = noiseMultiplier;
            this.maxNoiseFloor = maxNoiseFloor;
            this.hangoverFrames = Math.Max(1, hangoverFrames);
            this.preRollCapacity = Math.Max(0, preRollCapacity);
            this.preRoll = new Queue<byte[]>(this.preRollCapacity + 1);
            Reset();
        }

        public bool IsActive
        {
            get { return wasActive; }
        }

        public double NoiseFloor
        {
            get { return noiseFloor; }
        }

        public void Reset()
        {
            noiseFloor = 120.0;
            ResetActivity();
        }

        // The same room doesn't become quiet just because a turn ended.
        public void ResetActivity()
        {
            energyFrames=0;
            hangoverRemaining = 0;
            wasActive = false;
            ClearPreRoll();
        }

        public void ClearPreRoll()
        {
            while (preRoll.Count > 0)
            {
                byte[] old = preRoll.Dequeue();
                if (old != null)
                    Array.Clear(old, 0, old.Length);
            }
        }

        public List<byte[]> DrainPreRoll()
        {
            List<byte[]> frames = new List<byte[]>(preRoll.Count);
            while (preRoll.Count > 0)
            {
                frames.Add(preRoll.Dequeue());
            }
            return frames;
        }

        public VadResult Process(byte[] pcm16, int length)
        {
            double rms = ComputeRms(pcm16, length);
            // Speech varies much more than a steady fan.
            low=energyFrames==0 ? rms : Math.Min(low,rms);
            high=energyFrames==0 ? rms : Math.Max(high,rms);
            if(++energyFrames>=45)
            {
                if(low>noiseFloor && high<low*1.28) noiseFloor=Math.Min(maxNoiseFloor,low);
                energyFrames=0;
            }
            double threshold = Math.Max(minSpeechRms, noiseFloor * noiseMultiplier);
            bool isSpeech = rms >= threshold;

            if (isSpeech)
            {
                hangoverRemaining = hangoverFrames;
            }
            else
            {
                // Adapt noise floor slowly during non-speech frames.
                double alpha = rms < noiseFloor ? 0.12 : 0.03;
                noiseFloor = noiseFloor + alpha * (rms - noiseFloor);
                if (noiseFloor < 40.0)
                    noiseFloor = 40.0;
                else if (noiseFloor > maxNoiseFloor)
                    noiseFloor = maxNoiseFloor;

                if (hangoverRemaining > 0)
                    hangoverRemaining--;
            }

            bool isActive = isSpeech || hangoverRemaining > 0;
            bool justStarted = isActive && !wasActive;
            bool justEnded = !isActive && wasActive;
            wasActive = isActive;

            if (!isActive && preRollCapacity > 0 && pcm16 != null && length > 0)
            {
                // At 25 frames/s, recycling the oldest entry avoids 90,000 allocations per idle hour.
                byte[] copy = preRoll.Count == preRollCapacity ? preRoll.Dequeue() : null;
                if (copy == null || copy.Length != length)
                {
                    if (copy != null) Array.Clear(copy, 0, copy.Length);
                    copy = new byte[length];
                }
                Buffer.BlockCopy(pcm16, 0, copy, 0, length);
                preRoll.Enqueue(copy);
            }

            VadResult result;
            result.IsSpeechFrame = isSpeech;
            result.IsActive = isActive;
            result.JustStarted = justStarted;
            result.JustEnded = justEnded;
            result.Rms = rms;
            result.Threshold = threshold;
            return result;
        }

        public static double ComputeRms(byte[] pcm16, int length)
        {
            if (pcm16 == null || length < 2)
                return 0.0;

            int samples = length / 2;
            double sumSquares = 0.0;
            for (int i = 0; i < samples; i++)
            {
                int lo = pcm16[i * 2];
                int hi = pcm16[i * 2 + 1];
                short sample = (short)(lo | (hi << 8));
                double s = sample;
                sumSquares += s * s;
            }

            return Math.Sqrt(sumSquares / samples);
        }
    }
}
