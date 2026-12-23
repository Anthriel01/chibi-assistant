using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Chibi
{
    /// <summary>
    /// Configurable timeouts and limits for VoiceSession. Production uses Default;
    /// offline tests can supply shorter timeouts to run quickly and deterministically.
    /// </summary>
    internal sealed class VoiceTimingOptions
    {
        public int EndSilenceMs { get; set; }
        /// <summary>Longer pause allowed in one-shot mode, where a click can also end the recording.</summary>
        public int ManualEndSilenceMs { get; set; }
        public int PostWakeNoSpeechTimeoutMs { get; set; }
        public int ManualNoSpeechTimeoutMs { get; set; }
        public int MaxUtteranceMs { get; set; }
        public int MaxWakeBurstMs { get; set; }
        public int MinUtteranceSpeechMs { get; set; }

        public static VoiceTimingOptions Default
        {
            get
            {
                VoiceTimingOptions opt = new VoiceTimingOptions();
                opt.EndSilenceMs = 1250;
                opt.ManualEndSilenceMs = 2500;
                opt.PostWakeNoSpeechTimeoutMs = 5000;
                opt.ManualNoSpeechTimeoutMs = 8000;
                opt.MaxUtteranceMs = 90000;
                opt.MaxWakeBurstMs = 8000;
                opt.MinUtteranceSpeechMs = 160;
                return opt;
            }
        }
    }

    /// <summary>
    /// Offline voice capture and wake-word/dictation session.
    /// Uses winmm waveIn (16 kHz PCM16 mono) + energy VAD + Vosk Turkish recognizer (libvosk.dll)
    /// and delegates final multilingual transcription to Chibi.Dictation.Decode on a worker thread.
    /// Never blocks the caller/UI thread and never writes raw audio to disk.
    /// </summary>
    internal sealed class VoiceSession : IDisposable
    {
        private const int SampleRate = WaveInCapture.SampleRate;
        private const int BytesPerSecond = SampleRate * 2;
        private const int MaxQueuedFrames = 128;

        private readonly string voiceDirectoryOverride;
        private readonly Func<IAudioCapture> captureFactory;
        private readonly Func<byte[], string, CancellationToken, string> decodeDelegate;
        private readonly Func<IVoskRecognizer> recognizerOverrideFactory;
        private readonly VoiceTimingOptions timing;
        // 32 bytes per millisecond. Multiplying by the per-second rate first would overflow past 67 seconds.
        private int MaxUtteranceBytes { get { return timing.MaxUtteranceMs * (BytesPerSecond / 1000); } }

        private readonly object stateLock = new object();
        private long sessionGeneration;
        private CancellationTokenSource activeCts;
        private BlockingCollection<byte[]> activeQueue;
        private Task activeWorker;
        private bool activeRunning;
        private volatile bool manualSpeech;
        private volatile bool finishRequested;
        private bool disposed;

        internal Action<Action> Dispatch = action => action();
        private int workerThreadId;

        /// <summary>Raised on worker thread when voice status text changes (Turkish).</summary>
        public event Action<string> Status;

        /// <summary>Raised on worker thread with a final utterance draft. Caller must never auto-send without confirmation.</summary>
        public event Action<string> Draft;

        /// <summary>Raised on worker thread when the session turns off and resources are released.</summary>
        public event Action Finished;

        public VoiceSession()
            : this(null, CreateDefaultCapture, Dictation.Decode, null, VoiceTimingOptions.Default)
        {
        }

        internal VoiceSession(
            string voiceDirectoryOverride,
            Func<IAudioCapture> captureFactory,
            Func<byte[], string, CancellationToken, string> decodeDelegate,
            Func<IVoskRecognizer> recognizerOverrideFactory,
            VoiceTimingOptions timing)
        {
            this.voiceDirectoryOverride = voiceDirectoryOverride;
            this.captureFactory = captureFactory ?? CreateDefaultCapture;
            this.decodeDelegate = decodeDelegate ?? Dictation.Decode;
            this.recognizerOverrideFactory = recognizerOverrideFactory;
            this.timing = timing ?? VoiceTimingOptions.Default;
        }

        private static IAudioCapture CreateDefaultCapture()
        {
            return new WaveInCapture();
        }

        /// <summary>
        /// Starts offline voice listening on a background worker (never blocks UI).
        /// In warm mode, waits with low-CPU VAD for wakeWord (default "Mavi"), captures the following
        /// speech, emits Draft, and continues warm listening until Stop() or Dispose().
        /// In manual mode (warm == false), captures one utterance, emits Draft, releases resources, and raises Finished.
        /// </summary>
        public void Start(bool warm, string wakeWord)
        {
            long myGen;
            CancellationTokenSource myCts;
            BlockingCollection<byte[]> myQueue;
            Task previousWorker;
            CancellationTokenSource oldCts;
            BlockingCollection<byte[]> oldQueue;

            lock (stateLock)
            {
                if (disposed)
                    throw new ObjectDisposedException("VoiceSession");

                oldCts = activeCts;
                oldQueue = activeQueue;
                previousWorker = activeWorker;

                sessionGeneration++;
                myGen = sessionGeneration;
                myCts = new CancellationTokenSource();
                myQueue = new BlockingCollection<byte[]>(MaxQueuedFrames);

                activeCts = myCts;
                activeQueue = myQueue;
                activeRunning = true;
                manualSpeech = false;
                finishRequested = false;

                string normalizedWake = WakeWordMatcher.NormalizeDisplayWakeWord(wakeWord);
                Task worker = Task.Run(() => RunSession(myGen, warm, normalizedWake, myCts, myQueue, previousWorker));
                activeWorker = worker;
            }

            CancelQuietly(oldCts, oldQueue);
        }

        /// <summary>
        /// Immediately requests stop and release of microphone and native Vosk resources (never blocks UI).
        /// Raises Finished once when the active session shuts down.
        /// </summary>
        public void Stop()
        {
            CancellationTokenSource ctsToCancel = null;
            BlockingCollection<byte[]> queueToClose = null;

            lock (stateLock)
            {
                if (!activeRunning)
                    return;
                ctsToCancel = activeCts;
                queueToClose = activeQueue;
            }

            CancelQuietly(ctsToCancel, queueToClose);
        }

        /// <summary>
        /// Ends a one-shot recording that already contains speech and transcribes it.
        /// Returns false when there is nothing to keep, so the caller can stop instead.
        /// </summary>
        public bool Finish()
        {
            lock (stateLock)
            {
                if (disposed || !activeRunning || !manualSpeech || finishRequested)
                    return false;
                finishRequested = true;
                return true;
            }
        }

        public void Dispose()
        {
            CancellationTokenSource ctsToCancel;
            BlockingCollection<byte[]> queueToClose;
            Task workerToWait;

            lock (stateLock)
            {
                if (disposed)
                    return;
                disposed = true;
                sessionGeneration++;
                ctsToCancel = activeCts;
                queueToClose = activeQueue;
                workerToWait = activeWorker;
                activeCts = null;
                activeQueue = null;
                activeWorker = null;
                activeRunning = false;
            }

            CancelQuietly(ctsToCancel, queueToClose);

            if (workerToWait != null && Thread.CurrentThread.ManagedThreadId != Volatile.Read(ref workerThreadId))
            {
                try
                {
                    workerToWait.Wait(3000);
                }
                catch (AggregateException)
                {
                }
            }
        }

        private void RunSession(
            long gen,
            bool warm,
            string wakeWord,
            CancellationTokenSource cts,
            BlockingCollection<byte[]> queue,
            Task previousWorker)
        {
            IAudioCapture capture = null;
            VoskModelHandle model = null;
            IVoskRecognizer recognizer = null;
            MemoryStream wakeBurstPcm = new MemoryStream();
            MemoryStream utterancePcm = new MemoryStream();
            bool shouldFireFinished = true;

            try
            {
                // Serialize mic/native teardown before reopening so rapid Stop()->Start() never races.
                if (previousWorker != null)
                {
                    try { previousWorker.Wait(); }
                    catch (OperationCanceledException) { return; }
                    catch (AggregateException) { }
                }

                if (cts.IsCancellationRequested || !IsCurrent(gen))
                    return;

                Volatile.Write(ref workerThreadId, Thread.CurrentThread.ManagedThreadId);

                EmitStatus(gen, "Ses motoru hazırlanıyor…");

                if (recognizerOverrideFactory != null)
                {
                    recognizer = recognizerOverrideFactory();
                }
                else if (voiceDirectoryOverride==null)
                {
                    recognizer=new SessionRecognizer(cts.Token);
                }
                else
                {
                    VoicePaths paths = VoicePaths.Resolve(voiceDirectoryOverride);
                    VoskNative.EnsureLoaded(paths.LibraryPath);

                    if (cts.IsCancellationRequested || !IsCurrent(gen))
                        return;

                    model = new VoskModelHandle(paths.ModelDirectory);
                    recognizer = new VoskRecognizerHandle(model, SampleRate, true);
                }

                if (cts.IsCancellationRequested || !IsCurrent(gen))
                    return;

                int ignoreIncomingFrames = 0;
                capture = captureFactory();
                capture.Start(delegate(byte[] frame, int len)
                {
                    if (cts.IsCancellationRequested || Volatile.Read(ref ignoreIncomingFrames)!=0 || frame == null || len <= 0)
                        return;

                    byte[] payload;
                    if (len == frame.Length)
                    {
                        payload = frame;
                    }
                    else
                    {
                        payload = new byte[len];
                        Buffer.BlockCopy(frame, 0, payload, 0, len);
                    }

                    try
                    {
                        if (!queue.TryAdd(payload))
                        {
                            // Drop oldest frame under extreme backpressure so latency stays bounded.
                            byte[] dropped;
                            if (queue.TryTake(out dropped) && dropped != null)
                                Array.Clear(dropped, 0, dropped.Length);
                            queue.TryAdd(payload);
                        }
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                    catch (InvalidOperationException)
                    {
                    }
                });

                VoiceActivityDetector vad = new VoiceActivityDetector();
                List<string> fallbackSegments = new List<string>();

                bool capturing = !warm;
                bool speechHeardInCapture = false;
                int captureWaitMs = 0;
                int captureSpeechMs = 0;
                int captureSilenceMs = 0;
                int captureTotalMs = 0;
                bool wakeBurstActive = false;
                int wakeBurstMs = 0;
                long totalBytesFedToRec = 0;
                double recBaseSeconds = 0.0;
                int wakePartialQuietFrames = 0;

                if (warm)
                    EmitStatus(gen, "Hazır (\"" + wakeWord + "\" deyin)");
                else
                    EmitStatus(gen, "Dinliyorum…");

                int emptyWaits=0, quietMs=0;
                var remote=recognizer as SessionRecognizer;
                while (!cts.IsCancellationRequested && IsCurrent(gen))
                {
                    byte[] frame;
                    try
                    {
                        if (!queue.TryTake(out frame, 250, cts.Token))
                        {
                            if (++emptyWaits>=16) throw new VoiceException("Mikrofondan veri gelmiyor. Cihazı kontrol et.");
                            continue;
                        }
                        emptyWaits=0;
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (InvalidOperationException)
                    {
                        break;
                    }

                    if (frame == null || frame.Length == 0)
                        continue;

                    int frameMs = Math.Max(1, (int)Math.Round((frame.Length * 1000.0) / BytesPerSecond));
                    VadResult vadRes = vad.Process(frame, frame.Length);

                    if (!capturing)
                    {
                        // WARM IDLE: VAD gates Vosk so idle silence uses ~0% Vosk CPU.
                        if (!vadRes.IsActive && !vadRes.JustEnded)
                        {
                            if(remote!=null && remote.Loaded && (quietMs+=frameMs)>=30000)
                            {
                                remote.ReleaseModel();
                                totalBytesFedToRec=0;
                                quietMs=0;
                            }
                            Array.Clear(frame, 0, frame.Length);
                            continue;
                        }
                        quietMs=0;

                        int maxWakeBytes = (int)Math.Min(int.MaxValue, (((long)timing.MaxWakeBurstMs + 200L) * BytesPerSecond) / 1000L);

                        if (vadRes.JustStarted || (!wakeBurstActive && vadRes.IsActive))
                        {
                            wakeBurstActive = true;
                            wakeBurstMs = 0;
                            wakePartialQuietFrames = 0;
                            ClearStream(wakeBurstPcm);
                            recognizer.Reset();
                            recBaseSeconds = (double)totalBytesFedToRec / BytesPerSecond;

                            List<byte[]> preRoll = vad.DrainPreRoll();
                            for (int i = 0; i < preRoll.Count; i++)
                            {
                                byte[] pr = preRoll[i];
                                int prMs = Math.Max(1, (int)Math.Round((pr.Length * 1000.0) / BytesPerSecond));
                                AppendBounded(wakeBurstPcm, pr, maxWakeBytes);
                                wakeBurstMs += prMs;
                                recognizer.AcceptWaveform(pr, pr.Length);
                                totalBytesFedToRec += pr.Length;
                                Array.Clear(pr, 0, pr.Length);
                            }
                        }

                        if (wakeBurstActive)
                        {
                            AppendBounded(wakeBurstPcm, frame, maxWakeBytes);
                            wakeBurstMs += frameMs;

                            int endpoint = recognizer.AcceptWaveform(frame, frame.Length);
                            totalBytesFedToRec += frame.Length;
                            Array.Clear(frame, 0, frame.Length);

                            WakeMatch wakeHit = new WakeMatch();
                            bool wakeConfirmed = false;
                            if (endpoint > 0)
                            {
                                VoskDecodedResult res = recognizer.GetResult();
                                wakeHit = WakeWordMatcher.Match(res, wakeWord);
                                wakeConfirmed = wakeHit.Matched;
                            }
                            else
                            {
                                VoskDecodedResult partial = recognizer.GetPartialResult();
                                wakeHit = WakeWordMatcher.Match(partial, wakeWord);
                                if (wakeHit.Matched)
                                {
                                    // Confirm partial immediately if another word already started after wakeWord
                                    // (single-breath "Mavi ..."), or after brief voicing pause (2 quiet frames = 80 ms)
                                    // so wakeWord audio is finished and prefix words like "mavili" never false-trigger.
                                    if (!string.IsNullOrEmpty(wakeHit.TrailingText))
                                    {
                                        wakeConfirmed = true;
                                    }
                                    else if (!vadRes.IsSpeechFrame)
                                    {
                                        wakePartialQuietFrames++;
                                        if (wakePartialQuietFrames >= 2)
                                            wakeConfirmed = true;
                                    }
                                    else
                                    {
                                        wakePartialQuietFrames = 0;
                                    }
                                }
                                else
                                {
                                    wakePartialQuietFrames = 0;
                                }
                            }

                            if (!wakeConfirmed && (vadRes.JustEnded || wakeBurstMs >= timing.MaxWakeBurstMs))
                            {
                                VoskDecodedResult finalWake = recognizer.GetFinalResult();
                                wakeHit = WakeWordMatcher.Match(finalWake, wakeWord);
                                wakeConfirmed = wakeHit.Matched;
                                recognizer.Reset();
                                wakeBurstActive = false;
                                wakeBurstMs = 0;
                                wakePartialQuietFrames = 0;
                                if (!wakeConfirmed)
                                {
                                    // Preserve a name straddling two recognition windows.
                                    int maxOverlap = (int)Math.Min(BytesPerSecond * 3 / 4, Math.Max(0L, ((long)timing.MaxWakeBurstMs * BytesPerSecond) / 2000L));
                                    int tail = vadRes.IsActive ? Math.Min((int)wakeBurstPcm.Length, maxOverlap) : 0;
                                    tail &= ~1;
                                    var overlap = new byte[tail];
                                    if (tail > 0) Buffer.BlockCopy(wakeBurstPcm.GetBuffer(), (int)wakeBurstPcm.Length - tail, overlap, 0, tail);
                                    ClearStream(wakeBurstPcm);
                                    if (tail > 0)
                                    {
                                        recBaseSeconds = (double)totalBytesFedToRec / BytesPerSecond;
                                        wakeBurstPcm.Write(overlap, 0, tail);
                                        recognizer.AcceptWaveform(overlap, tail);
                                        totalBytesFedToRec += tail;
                                        wakeBurstActive = true;
                                        wakeBurstMs = (int)Math.Round((tail * 1000.0) / BytesPerSecond);
                                        Array.Clear(overlap, 0, tail);
                                    }
                                    continue;
                                }
                            }

                            if (wakeConfirmed)
                            {
                                // Extract post-wake audio from the current burst ONLY when Vosk already saw
                                // trailing words after the wake word (single-breath "Mavi ...").
                                byte[] postWakeAudio = !string.IsNullOrEmpty(wakeHit.TrailingText)
                                    ? ExtractPostWakeAudio(wakeBurstPcm, wakeHit, recBaseSeconds)
                                    : null;
                                ClearStream(wakeBurstPcm);
                                wakeBurstActive = false;
                                wakeBurstMs = 0;
                                wakePartialQuietFrames = 0;

                                vad.ClearPreRoll();
                                ClearStream(utterancePcm);
                                fallbackSegments.Clear();
                                recognizer.Reset();

                                capturing = true;
                                speechHeardInCapture = false;
                                captureWaitMs = 0;
                                captureSpeechMs = 0;
                                captureSilenceMs = 0;
                                captureTotalMs = 0;

                                EmitStatus(gen, "Dinliyorum…");

                                if (postWakeAudio != null && postWakeAudio.Length > 0)
                                {
                                    AppendBounded(utterancePcm, postWakeAudio, MaxUtteranceBytes);
                                    int postMs = Math.Max(1, (int)Math.Round((postWakeAudio.Length * 1000.0) / BytesPerSecond));
                                    captureTotalMs += postMs;
                                    if (VoiceActivityDetector.ComputeRms(postWakeAudio, postWakeAudio.Length) >= 240.0)
                                    {
                                        speechHeardInCapture = true;
                                        captureSpeechMs += postMs;
                                    }
                                    FeedFallbackRecognizer(recognizer, postWakeAudio, fallbackSegments, ref totalBytesFedToRec);
                                    Array.Clear(postWakeAudio, 0, postWakeAudio.Length);
                                }
                            }
                        }
                        else
                        {
                            Array.Clear(frame, 0, frame.Length);
                        }
                    }
                    else
                    {
                        // CAPTURING: either manual one-shot OR warm post-wake utterance.
                        if (!speechHeardInCapture)
                        {
                            if (vadRes.IsSpeechFrame)
                            {
                                speechHeardInCapture = true;
                                captureSilenceMs = 0;
                                captureSpeechMs += frameMs;

                                List<byte[]> preRoll = vad.DrainPreRoll();
                                for (int i = 0; i < preRoll.Count; i++)
                                {
                                    byte[] pr = preRoll[i];
                                    AppendBounded(utterancePcm, pr, MaxUtteranceBytes);
                                    captureTotalMs += Math.Max(1, (int)Math.Round((pr.Length * 1000.0) / BytesPerSecond));
                                    FeedFallbackRecognizer(recognizer, pr, fallbackSegments, ref totalBytesFedToRec);
                                    Array.Clear(pr, 0, pr.Length);
                                }

                                AppendBounded(utterancePcm, frame, MaxUtteranceBytes);
                                captureTotalMs += frameMs;
                                FeedFallbackRecognizer(recognizer, frame, fallbackSegments, ref totalBytesFedToRec);
                                Array.Clear(frame, 0, frame.Length);
                            }
                            else
                            {
                                captureWaitMs += frameMs;
                                Array.Clear(frame, 0, frame.Length);

                                int noSpeechLimit = warm
                                    ? timing.PostWakeNoSpeechTimeoutMs
                                    : timing.ManualNoSpeechTimeoutMs;

                                if (captureWaitMs >= noSpeechLimit)
                                {
                                    ClearStream(utterancePcm);
                                    fallbackSegments.Clear();
                                    recognizer.Reset();
                                    vad.Reset();

                                    if (warm)
                                    {
                                        capturing = false;
                                        EmitStatus(gen, "Hazır (\"" + wakeWord + "\" deyin)");
                                    }
                                    else
                                    {
                                        EmitStatus(gen, "Konuşma algılanmadı.");
                                        break;
                                    }
                                }
                            }
                        }
                        else
                        {
                            AppendBounded(utterancePcm, frame, MaxUtteranceBytes);
                            captureTotalMs += frameMs;
                            FeedFallbackRecognizer(recognizer, frame, fallbackSegments, ref totalBytesFedToRec);
                            Array.Clear(frame, 0, frame.Length);

                            if (vadRes.IsSpeechFrame)
                            {
                                captureSpeechMs += frameMs;
                                captureSilenceMs = 0;
                            }
                            else
                            {
                                captureSilenceMs += frameMs;
                            }

                            if (!warm)
                                manualSpeech = true;
                            bool finishing = !warm && finishRequested;
                            int endSilence = !warm && timing.ManualEndSilenceMs > 0 ? timing.ManualEndSilenceMs : timing.EndSilenceMs;
                            bool reachedEndSilence = finishing || captureSilenceMs >= endSilence;
                            bool reachedMaxLength = captureTotalMs >= timing.MaxUtteranceMs;

                            if (reachedEndSilence || reachedMaxLength)
                            {
                                bool enoughSpeech = captureSpeechMs >= timing.MinUtteranceSpeechMs && utterancePcm.Length > 0;

                                // If only a tiny tail (< MinUtteranceSpeechMs, e.g. end of "Mavi") was heard
                                // followed by silence, discard that tail and keep waiting for the real utterance
                                // until the no-speech timeout expires.
                                if (!enoughSpeech && !reachedMaxLength && !finishing)
                                {
                                    captureWaitMs += captureTotalMs;
                                    ClearStream(utterancePcm);
                                    fallbackSegments.Clear();
                                    recognizer.Reset();
                                    speechHeardInCapture = false;
                                    captureSpeechMs = 0;
                                    captureSilenceMs = 0;
                                    captureTotalMs = 0;

                                    int noSpeechLimit = warm
                                        ? timing.PostWakeNoSpeechTimeoutMs
                                        : timing.ManualNoSpeechTimeoutMs;

                                    if (captureWaitMs >= noSpeechLimit)
                                    {
                                        vad.Reset();
                                        if (warm)
                                        {
                                            capturing = false;
                                            EmitStatus(gen, "Hazır (\"" + wakeWord + "\" deyin)");
                                        }
                                        else
                                        {
                                            EmitStatus(gen, "Konuşma algılanmadı.");
                                            break;
                                        }
                                    }
                                    continue;
                                }

                                manualSpeech = false;
                                byte[] capturedPcm = utterancePcm.ToArray();
                                ClearStream(utterancePcm);

                                string fallback = FinalizeFallbackText(recognizer, fallbackSegments, warm ? wakeWord : null);
                                fallbackSegments.Clear();

                                if (!warm)
                                {
                                    // Manual one-shot: release microphone immediately before decoding!
                                    SafeStopAndDispose(ref capture);
                                }
                                else
                                {
                                    // Warm mode: pause queueing while worker decodes so mic stays open with zero buildup.
                                    Volatile.Write(ref ignoreIncomingFrames, 1);
                                    DrainAndZeroQueue(queue);
                                }

                                // Don't hold two speech models during multilingual transcription.
                                if(remote!=null) {remote.ReleaseModel();totalBytesFedToRec=0;}

                                try
                                {
                                    if (enoughSpeech && !cts.IsCancellationRequested && IsCurrent(gen))
                                    {
                                        EmitStatus(gen, "Çözümleniyor…");
                                        string finalText = DecodeUtterance(capturedPcm, fallback, cts.Token);
                                        if (!string.IsNullOrWhiteSpace(finalText) &&
                                            !cts.IsCancellationRequested &&
                                            IsCurrent(gen))
                                        {
                                            EmitDraft(gen, finalText);
                                        }
                                    }
                                }
                                finally
                                {
                                    Array.Clear(capturedPcm, 0, capturedPcm.Length);
                                }

                                if (!warm)
                                {
                                    break;
                                }

                                if (cts.IsCancellationRequested || !IsCurrent(gen))
                                    break;

                                // Keep warm listening after draft!
                                capturing = false;
                                speechHeardInCapture = false;
                                captureWaitMs = 0;
                                captureSpeechMs = 0;
                                captureSilenceMs = 0;
                                captureTotalMs = 0;
                                vad.Reset();
                                recognizer.Reset();
                                DrainAndZeroQueue(queue);
                                Volatile.Write(ref ignoreIncomingFrames, 0);
                                EmitStatus(gen, "Hazır (\"" + wakeWord + "\" deyin)");
                            }
                        }
                    }
                }
            }
            catch (VoiceException vex)
            {
                if (!cts.IsCancellationRequested && IsCurrent(gen))
                {
                    EmitStatus(gen, "Ses hatası: " + vex.Message);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!cts.IsCancellationRequested && IsCurrent(gen))
                {
                    EmitStatus(gen, "Ses hatası: " + ex.Message);
                }
            }
            finally
            {
                SafeStopAndDispose(ref capture);
                ClearStream(wakeBurstPcm);
                ClearStream(utterancePcm);
                wakeBurstPcm.Dispose();
                utterancePcm.Dispose();

                if (recognizer != null)
                {
                    try { recognizer.Dispose(); }
                    catch (Exception) { }
                }

                if (model != null)
                {
                    try { model.Dispose(); }
                    catch (Exception) { }
                }

                DrainAndZeroQueue(queue);
                try { queue.Dispose(); } catch (Exception) { }
                try { cts.Dispose(); } catch (Exception) { }

                lock (stateLock)
                {
                    if (gen == sessionGeneration && !disposed)
                    {
                        activeRunning = false;
                        activeCts = null;
                        activeQueue = null;
                    }
                    else
                    {
                        // Superseded by a newer Start() or already Dispose()d: do not fire stale Finished.
                        shouldFireFinished = false;
                    }
                }

                if (shouldFireFinished)
                {
                    EmitStatus(gen, "Kapalı");
                    EmitFinished(gen);
                }
            }
        }

        private string DecodeUtterance(byte[] pcm16Mono16k, string fallback, CancellationToken cancel)
        {
            string decoded;
            try
            {
                decoded = decodeDelegate(pcm16Mono16k, fallback, cancel);
            }
            catch (OperationCanceledException)
            {
                return string.Empty;
            }
            catch (Exception)
            {
                decoded = fallback;
            }

            if (cancel.IsCancellationRequested)
                return string.Empty;

            return (decoded ?? fallback ?? string.Empty).Trim();
        }

        private static void FeedFallbackRecognizer(
            IVoskRecognizer recognizer,
            byte[] pcm,
            List<string> segments,
            ref long totalBytesFedToRec)
        {
            int endpoint = recognizer.AcceptWaveform(pcm, pcm.Length);
            totalBytesFedToRec += pcm.Length;
            if (endpoint > 0)
            {
                VoskDecodedResult part = recognizer.GetResult();
                string text = (part != null ? part.Text : string.Empty).Trim();
                if (text.Length > 0)
                    segments.Add(text);
            }
        }

        private static string FinalizeFallbackText(IVoskRecognizer recognizer, List<string> segments, string wakeWordToStrip)
        {
            VoskDecodedResult finalRes = recognizer.GetFinalResult();
            recognizer.Reset();

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < segments.Count; i++)
            {
                if (sb.Length > 0)
                    sb.Append(' ');
                sb.Append(segments[i]);
            }

            string tail = (finalRes != null ? finalRes.Text : string.Empty).Trim();
            if (tail.Length > 0)
            {
                if (sb.Length > 0)
                    sb.Append(' ');
                sb.Append(tail);
            }

            string combined = sb.ToString().Trim();
            if (!string.IsNullOrEmpty(wakeWordToStrip))
                combined = WakeWordMatcher.StripLeadingWakeWord(combined, wakeWordToStrip);
            return combined;
        }

        private static byte[] ExtractPostWakeAudio(MemoryStream wakeBurstPcm, WakeMatch match, double baseSeconds)
        {
            if (wakeBurstPcm == null || wakeBurstPcm.Length == 0 || !match.HasEndTime)
                return null;

            double relativeEnd = match.EndSeconds - baseSeconds;
            if (relativeEnd <= 0.0)
                return null;

            // Align to 2-byte PCM16 sample boundary and add a small 20 ms guard after wake word end.
            long cutByte = (long)Math.Ceiling((relativeEnd + 0.02) * BytesPerSecond);
            if ((cutByte & 1) != 0)
                cutByte++;

            long total = wakeBurstPcm.Length;
            if (cutByte >= total)
                return null;

            int remaining = (int)(total - cutByte);
            if (remaining < 320) // Ignore negligible <10 ms fragments.
                return null;

            byte[] all = wakeBurstPcm.GetBuffer();
            byte[] slice = new byte[remaining];
            Buffer.BlockCopy(all, (int)cutByte, slice, 0, remaining);
            return slice;
        }

        private static void AppendBounded(MemoryStream stream, byte[] data, int maxBytes)
        {
            if (stream == null || data == null || data.Length == 0 || maxBytes <= 0)
                return;

            int room = maxBytes - (int)stream.Length;
            if (room <= 0)
                return;

            int toWrite = Math.Min(room, data.Length);
            if ((toWrite & 1) != 0)
                toWrite--;
            if (toWrite > 0)
                stream.Write(data, 0, toWrite);
        }

        private static void ClearStream(MemoryStream stream)
        {
            if (stream == null)
                return;
            if (stream.Capacity > 0)
            {
                try
                {
                    byte[] buf = stream.GetBuffer();
                    Array.Clear(buf, 0, buf.Length);
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
            stream.SetLength(0);
        }

        private static void DrainAndZeroQueue(BlockingCollection<byte[]> queue)
        {
            if (queue == null)
                return;
            try
            {
                byte[] item;
                while (queue.TryTake(out item))
                {
                    if (item != null)
                        Array.Clear(item, 0, item.Length);
                }
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private static void SafeStopAndDispose(ref IAudioCapture capture)
        {
            IAudioCapture current = capture;
            capture = null;
            if (current == null)
                return;
            try { current.Stop(); } catch (Exception) { }
            try { current.Dispose(); } catch (Exception) { }
        }

        private static void CancelQuietly(CancellationTokenSource cts, BlockingCollection<byte[]> queue)
        {
            if (cts != null)
            {
                try { cts.Cancel(); }
                catch (ObjectDisposedException) { }
            }
            if (queue != null)
            {
                try { queue.CompleteAdding(); }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            }
        }

        private bool IsCurrent(long gen)
        {
            lock (stateLock)
            {
                return !disposed && gen == sessionGeneration;
            }
        }

        private void EmitStatus(long gen, string text)
        {
            if (!IsCurrent(gen))
                return;
            Action<string> handler = Status;
            if (handler == null)
                return;
            try { Dispatch(delegate { if(IsCurrent(gen)) handler(text); }); }
            catch (Exception) { }
        }

        private void EmitDraft(long gen, string text)
        {
            if (!IsCurrent(gen))
                return;
            Action<string> handler = Draft;
            if (handler == null)
                return;
            try { Dispatch(delegate { if(IsCurrent(gen)) handler(text); }); }
            catch (Exception) { }
        }

        private void EmitFinished(long gen)
        {
            if (!IsCurrent(gen))
                return;
            Action handler = Finished;
            if (handler == null)
                return;
            try { Dispatch(delegate { if(IsCurrent(gen)) handler(); }); }
            catch (Exception) { }
        }
    }
}
