using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Chibi
{
    /// <summary>
    /// Test-only stub matching the parent's static Chibi.Dictation.Decode signature.
    /// tests\ is excluded from the main app build (just like tests\BridgeTests.cs).
    /// </summary>
    internal static class Dictation
    {
        public static Func<byte[], string, CancellationToken, string> Handler = null;

        public static string Decode(byte[] pcm16Mono16k, string fallback, CancellationToken cancel)
        {
            Func<byte[], string, CancellationToken, string> fn = Handler;
            if (fn != null)
                return fn(pcm16Mono16k, fallback, cancel);
            return fallback;
        }
    }

    /// <summary>
    /// Offline tests for src/Voice/*.cs. Uses zero live microphones and creates no audio files on disk.
    /// Covers unit tests (JSON, VAD, WakeWordMatcher, paths), real libvosk.dll + Turkish model integration,
    /// and deterministic VoiceSession warm/manual/cancel/fallback/lifecycle tests.
    /// </summary>
    internal static class VoiceTests
    {
        private static int failures;

        private static string ResolveDefaultVoiceDir()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new string[]
            {
                !string.IsNullOrWhiteSpace(baseDir) ? Path.Combine(baseDir, "voice") : null,
                Path.Combine(Environment.CurrentDirectory, "build", "voice"),
                Path.Combine(Environment.CurrentDirectory, "voice")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (!string.IsNullOrEmpty(candidates[i]) &&
                    File.Exists(Path.Combine(candidates[i], "libvosk.dll")))
                {
                    return Path.GetFullPath(candidates[i]);
                }
            }

            return !string.IsNullOrWhiteSpace(baseDir)
                ? Path.GetFullPath(Path.Combine(baseDir, "voice"))
                : Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "build", "voice"));
        }

        private static int Main(string[] args)
        {
            string voicePath = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
                ? args[0]
                : ResolveDefaultVoiceDir();

            TestVoskJsonParsing();
            TestWakeWordMatcher();
            TestVoiceActivityDetector();
            TestFrameReuse();
            TestManualFinishWithBacklog();
            TestVoicePaths(voicePath);
            TestRealVoskRuntimeAndTurkishModel(voicePath);
            TestRealVoskManualVoiceSession(voicePath);
            TestWarmIdleVadZeroVoskCalls();
            TestWarmWakePauseCaptureAndKeepListening();
            TestWarmDelayedPrompt();
            TestWarmSingleBreathSlicesAfterWakeWord();
            TestWarmSecondWakeSingleBreathCumulativeTimestamp();
            TestWarmSteadyNoiseAdaptationAndBurstRolloverAfter8s();
            TestWarmPrefixWordDoesNotFalseTrigger();
            TestWarmFalseStartReturnsToIdle();
            TestWarmMicroTailDiscardedBeforeUtterance();
            TestManualCancelDuringDecodeAndFallbackOnError();
            TestManualFinishKeepsSpeechWithDefaultLimits();
            TestMissingRuntimeReportsErrorAndFinishes();
            TestLifecycleRapidRestartAndDispose();
            TestDefaultConstructorBinding();

            Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void Check(string name, bool ok)
        {
            if (ok)
            {
                Console.WriteLine("PASS: " + name);
            }
            else
            {
                failures++;
                Console.WriteLine("FAIL: " + name);
            }
        }

        private static void TestVoskJsonParsing()
        {
            string finalJson = "{\"result\":[{\"conf\":0.95,\"end\":0.72,\"start\":0.30,\"word\":\"mavi\"},{\"conf\":0.88,\"end\":1.25,\"start\":0.80,\"word\":\"günaydın\"}],\"text\":\"mavi günaydın şğıİöüç\"}";
            VoskDecodedResult res = VoskNative.ParseResultJson(finalJson, false);
            Check("json final text preserves Turkish UTF-8", res.Text == "mavi günaydın şğıİöüç");
            Check("json final parses word timings", res.Words.Count == 2 && res.Words[0].Word == "mavi" && Math.Abs(res.Words[0].End - 0.72) < 0.001);

            string partialJson = "{\"partial\":\"mavi merhaba\",\"partial_result\":[{\"conf\":1.0,\"end\":0.52,\"start\":0.12,\"word\":\"mavi\"}]}";
            VoskDecodedResult part = VoskNative.ParseResultJson(partialJson, true);
            Check("json partial parses text and partial_result", part.Text == "mavi merhaba" && part.Words.Count == 1 && Math.Abs(part.Words[0].End - 0.52) < 0.001);

            VoskDecodedResult bad = VoskNative.ParseResultJson("{not valid json", false);
            Check("json parser handles malformed payload", bad.Text == string.Empty && bad.Words.Count == 0);
        }

        private static void TestWakeWordMatcher()
        {
            VoskDecodedResult timed = new VoskDecodedResult(
                "MAVİ bugün hava nasıl",
                new List<VoskWordTiming>
                {
                    new VoskWordTiming("MAVİ", 0.10, 0.48, 0.99),
                    new VoskWordTiming("bugün", 0.55, 0.90, 0.95)
                });

            WakeMatch m1 = WakeWordMatcher.Match(timed, "Mavi");
            Check("wake matcher handles Turkish İ/i case", m1.Matched && m1.HasEndTime && Math.Abs(m1.EndSeconds - 0.48) < 0.001 && m1.TrailingText == "bugün");

            VoskDecodedResult plain = new VoskDecodedResult("hey mavi saat kaç", null);
            WakeMatch m2 = WakeWordMatcher.Match(plain, "hey mavi");
            Check("wake matcher handles multi-word wake phrase", m2.Matched && !m2.HasEndTime && m2.TrailingText == "saat kaç");

            VoskDecodedResult miss = new VoskDecodedResult("mavili gökyüzü", null);
            Check("wake matcher rejects partial word overlap", !WakeWordMatcher.Match(miss, "Mavi").Matched);

            Check("strip leading wake word removes prefix and punctuation",
                WakeWordMatcher.StripLeadingWakeWord("Mavi, yarın toplantı var", "Mavi") == "yarın toplantı var");
            Check("strip leading wake word leaves non-matching text intact",
                WakeWordMatcher.StripLeadingWakeWord("yarın toplantı var", "Mavi") == "yarın toplantı var");
        }

        private static void TestVoiceActivityDetector()
        {
            VoiceActivityDetector vad = new VoiceActivityDetector();
            byte[] quiet = MakePcmFrame(0, 40);
            byte[] speech = MakePcmFrame(2400, 40);

            bool anyActiveDuringSilence = false;
            for (int i = 0; i < 20; i++)
            {
                VadResult r = vad.Process(quiet, quiet.Length);
                if (r.IsActive) anyActiveDuringSilence = true;
            }
            Check("VAD stays inactive on silence", !anyActiveDuringSilence);

            VadResult start = vad.Process(speech, speech.Length);
            List<byte[]> preRoll = vad.DrainPreRoll();
            Check("VAD triggers JustStarted and preserves pre-roll", start.IsSpeechFrame && start.IsActive && start.JustStarted && preRoll.Count == 8);

            // Hangover keeps active for 8 frames after speech stops, then ends cleanly.
            bool ended = false;
            int quietCount = 0;
            for (int i = 0; i < 12; i++)
            {
                VadResult r = vad.Process(quiet, quiet.Length);
                quietCount++;
                if (r.JustEnded)
                {
                    ended = true;
                    break;
                }
            }
            Check("VAD hangover ends cleanly after trailing silence", ended && quietCount == 8 && !vad.IsActive);

            // Steady fan-like noise above minSpeechRms adapts noise floor and goes inactive.
            VoiceActivityDetector fanVad = new VoiceActivityDetector();
            byte[] fanLow = MakePcmFrame(580, 40);
            byte[] fanHigh = MakePcmFrame(620, 40);
            for (int i = 0; i < 65; i++)
            {
                byte[] f = (i % 2 == 0) ? fanLow : fanHigh;
                fanVad.Process(f, f.Length);
            }
            Check("VAD adapts noise floor to steady fan noise and becomes inactive",
                fanVad.NoiseFloor >= 500.0 && !fanVad.IsActive);

            VadResult overFan = fanVad.Process(speech, speech.Length);
            Check("VAD still detects speech above adapted steady fan noise",
                overFan.IsSpeechFrame && overFan.IsActive && overFan.JustStarted);

            // Varying speech (syllable modulation) must NOT falsely raise noise floor or drop out.
            VoiceActivityDetector talkVad = new VoiceActivityDetector();
            byte[] softSyllable = MakePcmFrame(900, 40);
            byte[] loudSyllable = MakePcmFrame(2400, 40);
            bool droppedDuringTalk = false;
            for (int i = 0; i < 100; i++)
            {
                byte[] f = ((i / 3) % 2 == 0) ? loudSyllable : softSyllable;
                VadResult r = talkVad.Process(f, f.Length);
                if (!r.IsActive) droppedDuringTalk = true;
            }
            Check("VAD keeps varying continuous speech active without false noise-floor jump",
                !droppedDuringTalk && talkVad.IsActive && talkVad.NoiseFloor < 200.0);
        }

        private static void TestVoicePaths(string voicePath)
        {
            VoicePaths resolved = VoicePaths.Resolve(voicePath);
            Check("VoicePaths resolves installed libvosk.dll and Turkish model",
                File.Exists(resolved.LibraryPath) && File.Exists(Path.Combine(resolved.ModelDirectory, "final.mdl")));

            string missingDir = Path.Combine(Path.GetTempPath(), "chibi-missing-voice-" + Guid.NewGuid().ToString("N"));
            bool threw = false;
            try
            {
                VoicePaths.Resolve(missingDir);
            }
            catch (VoiceException vex)
            {
                threw = vex.Message.Contains("setup-voice.ps1");
            }
            Check("VoicePaths throws Turkish VoiceException when missing", threw);
        }

        private static void TestRealVoskRuntimeAndTurkishModel(string voicePath)
        {
            VoicePaths paths = VoicePaths.Resolve(voicePath);
            VoskNative.EnsureLoaded(paths.LibraryPath);

            using (VoskModelHandle model = new VoskModelHandle(paths.ModelDirectory))
            {
                Check("real Turkish Vosk model contains word 'mavi'", model.HasWord("mavi"));
                Check("real Turkish Vosk model contains word 'merhaba'", model.HasWord("merhaba"));

                using (VoskRecognizerHandle rec = new VoskRecognizerHandle(model, 16000f, true))
                {
                    byte[] silence1s = new byte[32000];
                    int r1 = rec.AcceptWaveform(silence1s, silence1s.Length);
                    VoskDecodedResult fin1 = rec.GetFinalResult();
                    Check("real Vosk accepts 16k PCM silence without error", r1 >= 0 && fin1.Text == string.Empty);

                    rec.Reset();
                    byte[] tone = MakePcmFrame(2200, 400);
                    int r2 = rec.AcceptWaveform(tone, tone.Length);
                    VoskDecodedResult fin2 = rec.GetFinalResult();
                    Check("real Vosk Reset and subsequent decode work cleanly", r2 >= 0 && fin2 != null);
                }

                using (VoskRecognizerHandle grm = new VoskRecognizerHandle(model, 16000f, "[\"mavi\", \"[unk]\"]", true))
                {
                    byte[] silence = new byte[6400];
                    Check("real Vosk grammar recognizer initializes and runs", grm.AcceptWaveform(silence, silence.Length) >= 0);
                }
            }
        }

        private static void TestRealVoskManualVoiceSession(string voicePath)
        {
            FakeAudioCapture capture = null;
            int callerThreadId = Thread.CurrentThread.ManagedThreadId;
            int decodeThreadId = -1;
            int capturedBytes = 0;
            bool captureReleasedBeforeDecodeReturn = false;
            string receivedFallback = null;

            List<string> drafts = new List<string>();
            List<string> statuses = new List<string>();
            ManualResetEventSlim finished = new ManualResetEventSlim(false);
            ManualResetEventSlim ready = new ManualResetEventSlim(false);

            VoiceTimingOptions opt = FastTiming();
            using (VoiceSession session = new VoiceSession(
                voicePath,
                delegate
                {
                    capture = new FakeAudioCapture();
                    return capture;
                },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    decodeThreadId = Thread.CurrentThread.ManagedThreadId;
                    capturedBytes = pcm != null ? pcm.Length : 0;
                    receivedFallback = fallback;
                    captureReleasedBeforeDecodeReturn = capture != null && capture.Stopped && capture.Disposed;
                    return "Whisper çok dilli çıktı";
                },
                null,
                opt))
            {
                session.Status += delegate(string s)
                {
                    lock (statuses) statuses.Add(s);
                    if (s == "Dinliyorum…") ready.Set();
                };
                session.Draft += delegate(string d)
                {
                    lock (drafts) drafts.Add(d);
                };
                session.Finished += delegate
                {
                    finished.Set();
                };

                Stopwatch sw = Stopwatch.StartNew();
                session.Start(false, null);
                sw.Stop();
                Check("manual Start returns immediately without blocking UI", sw.ElapsedMilliseconds < 250);
                Check("real Vosk manual session reaches Dinliyorum status", ready.Wait(10000));

                // Feed 160ms silence + 400ms speech + 500ms trailing silence (no live mic).
                capture.PushFrames(MakePcmFrame(0, 40), 4);
                capture.PushFrames(MakePcmFrame(2600, 40), 10);
                capture.PushFrames(MakePcmFrame(0, 40), 14);

                Check("real Vosk manual session finishes automatically after one shot", finished.Wait(10000));
            }

            Check("Dictation.Decode runs on worker thread (not caller thread)", decodeThreadId != -1 && decodeThreadId != callerThreadId);
            Check("Dictation.Decode receives valid 16k PCM16 mono bytes and fallback", capturedBytes > 0 && (capturedBytes % 2) == 0 && receivedFallback != null);
            Check("manual mode releases microphone before Dictation.Decode", captureReleasedBeforeDecodeReturn);
            Check("Draft receives final decoded text", drafts.Count == 1 && drafts[0] == "Whisper çok dilli çıktı");
        }

        private static void TestWarmIdleVadZeroVoskCalls()
        {
            FakeAudioCapture capture = null;
            ScriptedVoskRecognizer fakeRec = new ScriptedVoskRecognizer();
            int decodeCalls = 0;
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    Interlocked.Increment(ref decodeCalls);
                    return fallback;
                },
                delegate { return fakeRec; },
                FastTiming()))
            {
                session.Status += delegate(string s)
                {
                    if (s.StartsWith("Hazır")) ready.Set();
                };
                session.Finished += delegate { finished.Set(); };

                session.Start(true, "Mavi");
                Check("warm session enters Hazır state", ready.Wait(5000));

                // Feed 3 seconds (75 frames) of quiet background room noise.
                capture.PushFrames(MakePcmFrame(60, 40), 75);
                Thread.Sleep(250);

                session.Stop();
                Check("warm session stops cleanly on Stop()", finished.Wait(5000));
            }

            Check("VAD prevents Vosk calls during idle silence (0 calls)", fakeRec.AcceptCount == 0 && decodeCalls == 0);
            Check("capture released on Stop()", capture != null && capture.Stopped && capture.Disposed);
        }

        private static void TestWarmWakePauseCaptureAndKeepListening()
        {
            FakeAudioCapture capture = null;
            ScriptedVoskRecognizer fakeRec = new ScriptedVoskRecognizer();
            List<byte[]> decodedPcms = new List<byte[]>();
            List<string> decodedFallbacks = new List<string>();
            List<string> drafts = new List<string>();
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            ManualResetEventSlim listening = new ManualResetEventSlim(false);
            ManualResetEventSlim draftEvent = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);

            int readyCount = 0;

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    byte[] copy = new byte[pcm.Length];
                    Buffer.BlockCopy(pcm, 0, copy, 0, pcm.Length);
                    lock (decodedPcms)
                    {
                        decodedPcms.Add(copy);
                        decodedFallbacks.Add(fallback);
                    }
                    return "Whisper: " + fallback;
                },
                delegate { return fakeRec; },
                FastTiming()))
            {
                session.Status += delegate(string s)
                {
                    if (s.StartsWith("Hazır"))
                    {
                        Interlocked.Increment(ref readyCount);
                        ready.Set();
                    }
                    else if (s == "Dinliyorum…")
                    {
                        listening.Set();
                    }
                };
                session.Draft += delegate(string d)
                {
                    lock (drafts) drafts.Add(d);
                    draftEvent.Set();
                };
                session.Finished += delegate { finished.Set(); };

                session.Start(true, "Mavi");
                Check("warm multi-turn reaches Hazır", ready.Wait(5000));

                // Turn 1: say "Mavi" (amplitude 2100), pause (2 quiet frames confirm wake word!), then say utterance 1 (amplitude 4200).
                fakeRec.SetNextPartial("mavi", new VoskWordTiming("mavi", 0.05, 0.36, 0.99));
                capture.PushFrames(MakePcmFrame(2100, 40), 10);
                capture.PushFrames(MakePcmFrame(0, 40), 6);
                Check("warm wake word transitions to Dinliyorum", listening.Wait(5000));

                // Quiet consonants before the louder vowel must survive the wake-word hangover.
                capture.PushFrames(MakePcmFrame(200, 40), 2);
                fakeRec.SetNextPartial("", null);
                fakeRec.SetNextFinal("yarın hava nasıl");
                capture.PushFrames(MakePcmFrame(4200, 40), 12);
                capture.PushFrames(MakePcmFrame(0, 40), 14);

                Check("warm turn 1 emits Draft", draftEvent.Wait(5000));
                Check("warm stays listening after 1st Draft (returns to Hazır)", SpinWait.SpinUntil(() => Volatile.Read(ref readyCount) >= 2, 5000));

                // Turn 2: say "Mavi" again without restarting session!
                listening.Reset();
                draftEvent.Reset();
                fakeRec.SetNextPartial("mavi", new VoskWordTiming("mavi", 2.05, 2.36, 0.99));
                capture.PushFrames(MakePcmFrame(2100, 40), 10);
                capture.PushFrames(MakePcmFrame(0, 40), 6);
                Check("warm turn 2 wakes again automatically", listening.Wait(5000));

                fakeRec.SetNextPartial("", null);
                fakeRec.SetNextFinal("toplantıyı hatırlat");
                capture.PushFrames(MakePcmFrame(4500, 40), 12);
                capture.PushFrames(MakePcmFrame(0, 40), 14);

                Check("warm turn 2 emits 2nd Draft", draftEvent.Wait(5000));
                Check("warm returns to Hazır after 2nd Draft", SpinWait.SpinUntil(() => Volatile.Read(ref readyCount) >= 3, 5000));

                session.Stop();
                Check("warm multi-turn finishes on Stop()", finished.Wait(5000));
            }

            Check("both warm drafts received in order",
                drafts.Count == 2 &&
                drafts[0] == "Whisper: yarın hava nasıl" &&
                drafts[1] == "Whisper: toplantıyı hatırlat");

            // Verify PCM captured in Turn 1 did NOT include wake-word's 2100 amplitude audio (only 0 pre-roll + 4200 speech).
            bool wakeAudioExcluded = decodedPcms.Count == 2 && !ContainsAmplitudeNear(decodedPcms[0], 2100, 150) && ContainsAmplitudeNear(decodedPcms[0], 4200, 150);
            Check("warm mode captures ONLY speech after wake word (wake audio excluded)", wakeAudioExcluded);
            Check("warm pre-roll keeps the soft first consonant", decodedPcms.Count > 0 && ContainsAmplitudeNear(decodedPcms[0], 200, 20));
        }

        private static void TestWarmSingleBreathSlicesAfterWakeWord()
        {
            FakeAudioCapture capture = null;
            ScriptedVoskRecognizer fakeRec = new ScriptedVoskRecognizer();
            byte[] capturedPcm = null;
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            ManualResetEventSlim draftEvent = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);

            // Emit wake match ONLY after 12 frames (480ms): frames 0..5 (0..240ms) are "mavi" (amp 2000),
            // frames 6..11 (240..480ms) are "merhaba" (amp 5000) spoken in one continuous breath!
            fakeRec.TriggerPartialAfterAccepts = 12;
            fakeRec.SetNextPartial("mavi merhaba",
                new VoskWordTiming("mavi", 0.02, 0.24, 0.98),
                new VoskWordTiming("merhaba", 0.28, 0.48, 0.95));
            fakeRec.SetNextFinal("merhaba dünya");

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    capturedPcm = new byte[pcm.Length];
                    Buffer.BlockCopy(pcm, 0, capturedPcm, 0, pcm.Length);
                    return fallback;
                },
                delegate { return fakeRec; },
                FastTiming()))
            {
                session.Status += delegate(string s) { if (s.StartsWith("Hazır")) ready.Set(); };
                session.Draft += delegate { draftEvent.Set(); };
                session.Finished += delegate { finished.Set(); };

                session.Start(true, "Mavi");
                ready.Wait(5000);

                capture.PushFrames(MakePcmFrame(2000, 40), 6); // 0..240ms: "Mavi"
                capture.PushFrames(MakePcmFrame(5000, 40), 10); // 240..640ms: "merhaba dünya"
                capture.PushFrames(MakePcmFrame(0, 40), 14); // trailing silence

                Check("single-breath wake+speech produces Draft", draftEvent.Wait(5000));
                session.Stop();
                finished.Wait(5000);
            }

            Check("single-breath slices strictly after wake word end (keeps 5000, excludes 2000)",
                capturedPcm != null &&
                !ContainsAmplitudeNear(capturedPcm, 2000, 150) &&
                ContainsAmplitudeNear(capturedPcm, 5000, 150));
        }

        private static void TestWarmSecondWakeSingleBreathCumulativeTimestamp()
        {
            FakeAudioCapture capture = null;
            ScriptedVoskRecognizer fakeRec = new ScriptedVoskRecognizer();
            List<byte[]> decodedPcms = new List<byte[]>();
            List<string> drafts = new List<string>();
            int readyCount = 0;
            ManualResetEventSlim draftEvent = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);

            double turn1WakeEnd = 0.0;
            double turn2WakeEnd = 0.0;
            int turn1PostFrames = 0;
            int turn2PostFrames = 0;
            int turnIndex = 0;

            fakeRec.OnAccept = delegate(byte[] pcm, int len, int resetCount)
            {
                int currentTurn = Volatile.Read(ref turnIndex);
                double nowSec = (double)fakeRec.TotalBytesAccepted / (WaveInCapture.SampleRate * 2);
                if (currentTurn == 1)
                {
                    if (ContainsAmplitudeNear(pcm, 2000, 150))
                        turn1WakeEnd = nowSec;
                    else if (ContainsAmplitudeNear(pcm, 4600, 150))
                        Interlocked.Increment(ref turn1PostFrames);
                }
                else if (currentTurn == 2)
                {
                    if (ContainsAmplitudeNear(pcm, 2200, 150))
                        turn2WakeEnd = nowSec;
                    else if (ContainsAmplitudeNear(pcm, 5400, 150))
                        Interlocked.Increment(ref turn2PostFrames);
                }
            };

            fakeRec.PartialFactory = delegate(long totalBytes, int acceptsSinceReset)
            {
                int currentTurn = Volatile.Read(ref turnIndex);
                double nowSec = (double)totalBytes / (WaveInCapture.SampleRate * 2);
                if (currentTurn == 1 && Volatile.Read(ref turn1PostFrames) >= 8 && turn1WakeEnd > 0.0)
                {
                    return new VoskDecodedResult(
                        "mavi birinci",
                        new List<VoskWordTiming>
                        {
                            new VoskWordTiming("mavi", turn1WakeEnd - 0.24, turn1WakeEnd, 0.99),
                            new VoskWordTiming("birinci", turn1WakeEnd + 0.02, nowSec, 0.96)
                        });
                }
                if (currentTurn == 2 && Volatile.Read(ref turn2PostFrames) >= 8 && turn2WakeEnd > 0.0)
                {
                    return new VoskDecodedResult(
                        "mavi ikinci",
                        new List<VoskWordTiming>
                        {
                            new VoskWordTiming("mavi", turn2WakeEnd - 0.24, turn2WakeEnd, 0.99),
                            new VoskWordTiming("ikinci", turn2WakeEnd + 0.02, nowSec, 0.96)
                        });
                }
                return new VoskDecodedResult(string.Empty, null);
            };

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    byte[] copy = new byte[pcm.Length];
                    Buffer.BlockCopy(pcm, 0, copy, 0, pcm.Length);
                    lock (decodedPcms) decodedPcms.Add(copy);
                    return fallback;
                },
                delegate { return fakeRec; },
                FastTiming()))
            {
                session.Status += delegate(string s)
                {
                    if (s.StartsWith("Hazır")) Interlocked.Increment(ref readyCount);
                };
                session.Draft += delegate(string d)
                {
                    lock (drafts) drafts.Add(d);
                    draftEvent.Set();
                };
                session.Finished += delegate { finished.Set(); };

                session.Start(true, "Mavi");
                Check("cumulative single-breath session reaches Hazır",
                    SpinWait.SpinUntil(() => Volatile.Read(ref readyCount) >= 1, 5000));

                // Turn 1: single-breath "Mavi birinci" followed immediately by silence (no extra speech frames!).
                Volatile.Write(ref turnIndex, 1);
                fakeRec.SetNextFinal("birinci");
                capture.PushFrames(MakePcmFrame(0, 40), 4);
                capture.PushFrames(MakePcmFrame(2000, 40), 6); // "Mavi"
                capture.PushFrames(MakePcmFrame(4600, 40), 8); // "birinci"
                capture.PushFrames(MakePcmFrame(0, 40), 14);

                Check("turn 1 single-breath emits Draft", draftEvent.Wait(5000));
                Check("returns to Hazır before 2nd cumulative wake",
                    SpinWait.SpinUntil(() => Volatile.Read(ref readyCount) >= 2, 5000));

                // Turn 2: second Vosk wake in a single breath with cumulative timestamp (> 1.5s).
                draftEvent.Reset();
                Volatile.Write(ref turnIndex, 2);
                fakeRec.SetNextFinal("ikinci");
                capture.PushFrames(MakePcmFrame(0, 40), 4);
                capture.PushFrames(MakePcmFrame(2200, 40), 6); // "Mavi"
                capture.PushFrames(MakePcmFrame(5400, 40), 8); // "ikinci" (only spoken inside wake burst!)
                capture.PushFrames(MakePcmFrame(0, 40), 14);

                Check("turn 2 single-breath emits Draft with cumulative Vosk timestamp", draftEvent.Wait(5000));

                session.Stop();
                finished.Wait(5000);
            }

            Check("turn 2 Vosk timestamp is genuinely cumulative (> 1.5s after turn 1)",
                turn1WakeEnd > 0.0 && turn2WakeEnd > 1.5);
            Check("both single-breath drafts received in order",
                drafts.Count == 2 && drafts[0] == "birinci" && drafts[1] == "ikinci");
            Check("turn 1 slices strictly after wake word (keeps 4600, excludes 2000)",
                decodedPcms.Count == 2 &&
                !ContainsAmplitudeNear(decodedPcms[0], 2000, 150) &&
                ContainsAmplitudeNear(decodedPcms[0], 4600, 150));
            Check("turn 2 slices strictly after cumulative wake word end (keeps 5400, excludes 2200)",
                decodedPcms.Count == 2 &&
                !ContainsAmplitudeNear(decodedPcms[1], 2200, 150) &&
                ContainsAmplitudeNear(decodedPcms[1], 5400, 150));
        }

        private static void TestWarmSteadyNoiseAdaptationAndBurstRolloverAfter8s()
        {
            // Part A: steady fan noise adapts in warm VoiceSession -> stops calling Vosk -> still wakes on speech.
            FakeAudioCapture fanCapture = null;
            ScriptedVoskRecognizer fanRec = new ScriptedVoskRecognizer();
            List<string> fanDrafts = new List<string>();
            ManualResetEventSlim fanReady = new ManualResetEventSlim(false);
            ManualResetEventSlim fanListening = new ManualResetEventSlim(false);
            ManualResetEventSlim fanDraftEvent = new ManualResetEventSlim(false);
            ManualResetEventSlim fanFinished = new ManualResetEventSlim(false);

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { fanCapture = new FakeAudioCapture(); return fanCapture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel) { return fallback; },
                delegate { return fanRec; },
                FastTiming()))
            {
                session.Status += delegate(string s)
                {
                    if (s.StartsWith("Hazır")) fanReady.Set();
                    if (s == "Dinliyorum…") fanListening.Set();
                };
                session.Draft += delegate(string d)
                {
                    lock (fanDrafts) fanDrafts.Add(d);
                    fanDraftEvent.Set();
                };
                session.Finished += delegate { fanFinished.Set(); };

                session.Start(true, "Mavi");
                Check("steady-noise warm session reaches Hazır", fanReady.Wait(5000));

                byte[] fanA = MakePcmFrame(580, 40);
                byte[] fanB = MakePcmFrame(620, 40);
                for (int i = 0; i < 80; i++)
                {
                    fanCapture.PushFrames((i % 2 == 0) ? fanA : fanB, 1, 2);
                }
                Thread.Sleep(120);
                int acceptsAfterAdaptation = fanRec.AcceptCount;

                // More steady fan noise must not invoke Vosk at all.
                for (int i = 0; i < 40; i++)
                {
                    fanCapture.PushFrames((i % 2 == 0) ? fanA : fanB, 1, 2);
                }
                Thread.Sleep(120);
                Check("warm session stops calling Vosk after adapting to steady fan noise",
                    fanRec.AcceptCount == acceptsAfterAdaptation);

                // Speech over the same steady fan floor still wakes and captures Draft.
                fanRec.SetNextPartial("mavi", new VoskWordTiming("mavi", 0.10, 0.36, 0.99));
                fanCapture.PushFrames(MakePcmFrame(2600, 40), 8, 3);
                fanCapture.PushFrames(fanA, 6, 3);
                Check("warm session wakes over adapted steady fan noise", fanListening.Wait(5000));

                fanRec.SetNextPartial("", null);
                fanRec.SetNextFinal("fan üstü komut");
                fanCapture.PushFrames(MakePcmFrame(4200, 40), 10, 3);
                fanCapture.PushFrames(fanA, 14, 3);
                Check("warm session emits Draft over adapted steady fan noise",
                    fanDraftEvent.Wait(5000) && fanDrafts.Count == 1 && fanDrafts[0] == "fan üstü komut");

                int afterDraft = fanRec.AcceptCount;
                fanCapture.PushFrames(fanB, 22, 3);
                Thread.Sleep(100);
                Check("steady fan does not reload the recognizer after a draft", fanRec.AcceptCount == afterDraft);

                session.Stop();
                fanFinished.Wait(5000);
            }

            // Part B: continuous talking beyond 8s (production MaxWakeBurstMs = 8000) rolls over burst
            // with overlap and still catches a single-breath wake word spoken after 8s!
            FakeAudioCapture talkCapture = null;
            ScriptedVoskRecognizer talkRec = new ScriptedVoskRecognizer();
            byte[] capturedAfter8s = null;
            List<string> talkDrafts = new List<string>();
            ManualResetEventSlim talkReady = new ManualResetEventSlim(false);
            ManualResetEventSlim talkListening = new ManualResetEventSlim(false);
            ManualResetEventSlim talkDraftEvent = new ManualResetEventSlim(false);
            ManualResetEventSlim talkFinished = new ManualResetEventSlim(false);

            bool overlapSawRecentTail = false;
            int wakeArmed = 0;
            double post8sWakeEnd = 0.0;
            int post8sTailFrames = 0;

            talkRec.OnAccept = delegate(byte[] pcm, int len, int resetCount)
            {
                // Rollover feeds a 750ms overlap chunk (> single 40ms frame = 1280 bytes) right after Reset().
                if (resetCount >= 2 && len > WaveInCapture.FrameBytes)
                {
                    if (ContainsAmplitudeNear(pcm, 2900, 150))
                        overlapSawRecentTail = true;
                }
                if (Volatile.Read(ref wakeArmed) == 1)
                {
                    double nowSec = (double)talkRec.TotalBytesAccepted / (WaveInCapture.SampleRate * 2);
                    if (ContainsAmplitudeNear(pcm, 2400, 150))
                        post8sWakeEnd = nowSec;
                    else if (ContainsAmplitudeNear(pcm, 5200, 150))
                        Interlocked.Increment(ref post8sTailFrames);
                }
            };

            talkRec.PartialFactory = delegate(long totalBytes, int acceptsSinceReset)
            {
                if (Volatile.Read(ref wakeArmed) == 1 &&
                    Volatile.Read(ref post8sTailFrames) >= 8 &&
                    post8sWakeEnd > 0.0)
                {
                    double nowSec = (double)totalBytes / (WaveInCapture.SampleRate * 2);
                    return new VoskDecodedResult(
                        "mavi devam",
                        new List<VoskWordTiming>
                        {
                            new VoskWordTiming("mavi", post8sWakeEnd - 0.24, post8sWakeEnd, 0.99),
                            new VoskWordTiming("devam", post8sWakeEnd + 0.02, nowSec, 0.95)
                        });
                }
                return new VoskDecodedResult(string.Empty, null);
            };

            VoiceTimingOptions eightSecTiming = FastTiming();
            eightSecTiming.MaxWakeBurstMs = 8000;

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { talkCapture = new FakeAudioCapture(); return talkCapture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    capturedAfter8s = new byte[pcm.Length];
                    Buffer.BlockCopy(pcm, 0, capturedAfter8s, 0, pcm.Length);
                    return fallback;
                },
                delegate { return talkRec; },
                eightSecTiming))
            {
                session.Status += delegate(string s)
                {
                    if (s.StartsWith("Hazır")) talkReady.Set();
                    if (s == "Dinliyorum…") talkListening.Set();
                };
                session.Draft += delegate(string d)
                {
                    lock (talkDrafts) talkDrafts.Add(d);
                    talkDraftEvent.Set();
                };
                session.Finished += delegate { talkFinished.Set(); };

                session.Start(true, "Mavi");
                Check("8s continuous-talk session reaches Hazır", talkReady.Wait(5000));

                // 4 pre-roll silence frames (160ms), then 8.4s (210 frames) of uninterrupted varying speech.
                talkCapture.PushFrames(MakePcmFrame(0, 40), 4, 2);
                byte[] talkLow = MakePcmFrame(1000, 40);
                byte[] talkHigh = MakePcmFrame(2600, 40);
                byte[] boundaryMarker = MakePcmFrame(2900, 40);

                for (int i = 0; i < 210; i++)
                {
                    byte[] f;
                    if (i >= 186 && i <= 198 && (i % 2 == 0))
                        f = boundaryMarker;
                    else
                        f = ((i / 3) % 2 == 0) ? talkHigh : talkLow;
                    talkCapture.PushFrames(f, 1, 2);
                }

                // Wait until the 8s rollover has occurred (ResetCount >= 2: initial burst start + 8s rollover).
                bool rolledOver = SpinWait.SpinUntil(() => talkRec.ResetCount >= 2, 5000);
                Check("continuous talking > 8s rolls over wake burst instead of stalling", rolledOver);
                Check("8s wake burst rollover preserves most recent tail in overlap", overlapSawRecentTail);

                // Still talking continuously (zero silence gap!) after 8s -> say "Mavi devam" in single breath!
                Volatile.Write(ref wakeArmed, 1);
                talkRec.SetNextFinal("devam");

                talkCapture.PushFrames(MakePcmFrame(2400, 40), 6, 3); // "Mavi"
                talkCapture.PushFrames(MakePcmFrame(5200, 40), 8, 3); // "devam"
                talkCapture.PushFrames(MakePcmFrame(0, 40), 14, 3);

                Check("wake word after > 8s continuous talk triggers Dinliyorum", talkListening.Wait(5000));
                Check("wake word after > 8s continuous talk emits Draft",
                    talkDraftEvent.Wait(5000) && talkDrafts.Count == 1 && talkDrafts[0] == "devam");

                session.Stop();
                talkFinished.Wait(5000);
            }

            Check("post-8s single-breath slices strictly after wake word (keeps 5200, excludes 2400)",
                capturedAfter8s != null &&
                !ContainsAmplitudeNear(capturedAfter8s, 2400, 150) &&
                ContainsAmplitudeNear(capturedAfter8s, 5200, 150));
        }

        private static void TestWarmPrefixWordDoesNotFalseTrigger()
        {
            FakeAudioCapture capture = null;
            ScriptedVoskRecognizer fakeRec = new ScriptedVoskRecognizer();
            int listeningCount = 0;
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel) { return fallback; },
                delegate { return fakeRec; },
                FastTiming()))
            {
                session.Status += delegate(string s)
                {
                    if (s.StartsWith("Hazır")) ready.Set();
                    if (s == "Dinliyorum…") Interlocked.Increment(ref listeningCount);
                };
                session.Finished += delegate { finished.Set(); };

                session.Start(true, "Mavi");
                ready.Wait(5000);

                // Mid-word partial briefly emits "mavi" while user is still speaking "mavili", then updates to "mavili".
                fakeRec.SetNextPartial("mavi", new VoskWordTiming("mavi", 0.04, 0.20, 0.80));
                capture.PushFrames(MakePcmFrame(2200, 40), 5);
                fakeRec.SetNextPartial("mavili", new VoskWordTiming("mavili", 0.04, 0.40, 0.95));
                fakeRec.SetNextFinal("mavili");
                capture.PushFrames(MakePcmFrame(2200, 40), 5);
                capture.PushFrames(MakePcmFrame(0, 40), 12);
                Thread.Sleep(150);

                session.Stop();
                finished.Wait(5000);
            }

            Check("prefix word 'mavili' does not false-trigger wake word 'Mavi'", Volatile.Read(ref listeningCount) == 0);
        }

        private static void TestWarmDelayedPrompt()
        {
            var capture = new FakeAudioCapture();
            var rec = new ScriptedVoskRecognizer();
            using (var ready = new ManualResetEventSlim())
            using (var enter = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var listening = new ManualResetEventSlim())
            using (var draft = new ManualResetEventSlim())
            using (var session = new VoiceSession(null, () => capture, (pcm, text, cancel) => "tamam", () => rec, FastTiming()))
            {
                rec.OnAccept = delegate { enter.Set(); release.Wait(5000); };
                rec.SetNextPartial("mavi", new VoskWordTiming("mavi", .02, .24, .99));
                session.Status += s => {
                    if (s.StartsWith("Hazır")) ready.Set();
                    if (s == "Dinliyorum…") listening.Set();
                };
                session.Draft += s => draft.Set();
                session.Start(true, "Mavi");
                Check("delayed wake ready", ready.Wait(5000));
                capture.PushFrames(MakePcmFrame(2700, 40), 8, 0);
                Check("first wake stalls for model load", enter.Wait(3000));
                capture.PushFrames(MakePcmFrame(0, 40), 30, 0);
                release.Set();
                Check("wake confirmed after backlog", listening.Wait(3000));
                rec.SetNextPartial("", null);
                capture.PushFrames(MakePcmFrame(3300, 40), 12, 2);
                capture.PushFrames(MakePcmFrame(0, 40), 15, 2);
                Check("silence before the prompt does not consume the answer window", draft.Wait(3000));
            }
        }

        private static void TestWarmFalseStartReturnsToIdle()
        {
            FakeAudioCapture capture = null;
            ScriptedVoskRecognizer fakeRec = new ScriptedVoskRecognizer();
            int decodeCalls = 0;
            int draftCalls = 0;
            int readyCount = 0;
            ManualResetEventSlim listening = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    Interlocked.Increment(ref decodeCalls);
                    return fallback;
                },
                delegate { return fakeRec; },
                FastTiming()))
            {
                session.Status += delegate(string s)
                {
                    if (s.StartsWith("Hazır")) Interlocked.Increment(ref readyCount);
                    if (s == "Dinliyorum…") listening.Set();
                };
                session.Draft += delegate { Interlocked.Increment(ref draftCalls); };
                session.Finished += delegate { finished.Set(); };

                session.Start(true, "Mavi");
                SpinWait.SpinUntil(() => Volatile.Read(ref readyCount) >= 1, 5000);

                fakeRec.SetNextPartial("mavi", new VoskWordTiming("mavi", 0.04, 0.30, 0.99));
                capture.PushFrames(MakePcmFrame(2100, 40), 8);
                // Say nothing after wake word -> first 2 quiet frames confirm wake, remaining silence exceeds PostWakeNoSpeechTimeoutMs.
                capture.PushFrames(MakePcmFrame(0, 40), 22);
                Check("false start wakes into Dinliyorum", listening.Wait(5000));
                Check("false start returns smoothly to Hazır", SpinWait.SpinUntil(() => Volatile.Read(ref readyCount) >= 2, 5000));

                session.Stop();
                finished.Wait(5000);
            }

            Check("false start never calls Dictation.Decode or Draft", decodeCalls == 0 && draftCalls == 0);
        }

        private static void TestWarmMicroTailDiscardedBeforeUtterance()
        {
            FakeAudioCapture capture = null;
            ScriptedVoskRecognizer fakeRec = new ScriptedVoskRecognizer();
            List<string> drafts = new List<string>();
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            ManualResetEventSlim listening = new ManualResetEventSlim(false);
            ManualResetEventSlim draftEvent = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel) { return fallback; },
                delegate { return fakeRec; },
                FastTiming()))
            {
                session.Status += delegate(string s)
                {
                    if (s.StartsWith("Hazır")) ready.Set();
                    if (s == "Dinliyorum…") listening.Set();
                };
                session.Draft += delegate(string d)
                {
                    lock (drafts) drafts.Add(d);
                    draftEvent.Set();
                };
                session.Finished += delegate { finished.Set(); };

                session.Start(true, "Mavi");
                ready.Wait(5000);

                fakeRec.SetNextPartial("mavi", new VoskWordTiming("mavi", 0.04, 0.28, 0.99));
                capture.PushFrames(MakePcmFrame(2100, 40), 8);
                capture.PushFrames(MakePcmFrame(0, 40), 3);
                listening.Wait(5000);

                // 80ms micro-tail (< MinUtteranceSpeechMs 160ms), then silence exceeding EndSilenceMs, then REAL speech!
                fakeRec.SetNextPartial("", null);
                fakeRec.SetNextFinal("gerçek cümle");
                capture.PushFrames(MakePcmFrame(2100, 40), 2);
                capture.PushFrames(MakePcmFrame(0, 40), 10);
                capture.PushFrames(MakePcmFrame(4000, 40), 10);
                capture.PushFrames(MakePcmFrame(0, 40), 14);

                Check("micro-tail after wake word is discarded and real utterance is captured",
                    draftEvent.Wait(5000) && drafts.Count == 1 && drafts[0] == "gerçek cümle");

                session.Stop();
                finished.Wait(5000);
            }
        }

        private static void TestManualCancelDuringDecodeAndFallbackOnError()
        {
            // 1. Cancel during slow Dictation.Decode via Stop()
            FakeAudioCapture capture = null;
            ScriptedVoskRecognizer fakeRec = new ScriptedVoskRecognizer();
            fakeRec.SetNextFinal("yedek türkçe metin");
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            ManualResetEventSlim inDecode = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);
            bool cancelObserved = false;
            int draftCount = 0;

            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    inDecode.Set();
                    cancelObserved = cancel.WaitHandle.WaitOne(5000);
                    cancel.ThrowIfCancellationRequested();
                    return "should not emit";
                },
                delegate { return fakeRec; },
                FastTiming()))
            {
                session.Status += delegate(string s) { if (s == "Dinliyorum…") ready.Set(); };
                session.Draft += delegate { Interlocked.Increment(ref draftCount); };
                session.Finished += delegate { finished.Set(); };

                session.Start(false, null);
                ready.Wait(5000);
                capture.PushFrames(MakePcmFrame(3000, 40), 10);
                capture.PushFrames(MakePcmFrame(0, 40), 14);

                Check("decode started on worker", inDecode.Wait(5000));
                Stopwatch sw = Stopwatch.StartNew();
                session.Stop();
                sw.Stop();
                Check("Stop() returns immediately without blocking UI", sw.ElapsedMilliseconds < 150);
                Check("Stop() finishes session cleanly", finished.Wait(5000));
            }

            Check("Stop() cancels Dictation.Decode token and suppresses Draft", cancelObserved && draftCount == 0);

            // 2. Non-cancel exception inside Dictation.Decode falls back safely to Vosk Turkish text.
            FakeAudioCapture capture2 = null;
            ScriptedVoskRecognizer fakeRec2 = new ScriptedVoskRecognizer();
            fakeRec2.SetNextFinal("vosk türkçe yedek");
            ManualResetEventSlim ready2 = new ManualResetEventSlim(false);
            ManualResetEventSlim finished2 = new ManualResetEventSlim(false);
            string gotDraft = null;

            using (VoiceSession session2 = new VoiceSession(
                null,
                delegate { capture2 = new FakeAudioCapture(); return capture2; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    throw new InvalidOperationException("whisper missing");
                },
                delegate { return fakeRec2; },
                FastTiming()))
            {
                session2.Status += delegate(string s) { if (s == "Dinliyorum…") ready2.Set(); };
                session2.Draft += delegate(string d) { gotDraft = d; };
                session2.Finished += delegate { finished2.Set(); };

                session2.Start(false, null);
                ready2.Wait(5000);
                capture2.PushFrames(MakePcmFrame(3000, 40), 10);
                capture2.PushFrames(MakePcmFrame(0, 40), 14);
                finished2.Wait(5000);
            }

            Check("Dictation.Decode exception falls back to Vosk Turkish text", gotDraft == "vosk türkçe yedek");
        }

        private static void TestFrameReuse()
        {
            var queue = new AudioFrameQueue(8);
            var vad = new VoiceActivityDetector();
            byte[] input = new byte[WaveInCapture.FrameBytes], frame;
            bool last;
            input[0] = 17;
            queue.Write(input, input.Length);
            input[0] = 0;
            Check("capture driver may immediately reuse its frame", queue.Read(out frame, out last, 0) && frame[0] == 17 && !last);
            queue.Return(frame);
            Check("returned frames are cleared", frame.All(b => b == 0));
            for (int i = 0; i < 20; i++) vad.Process(input, input.Length);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 90000; i++)
            {
                input[0] = (byte)(i % 100);
                queue.Write(input, input.Length);
                if (!queue.Read(out frame, out last, 0)) throw new Exception("idle frame lost");
                vad.Process(frame, frame.Length);
                queue.Return(frame);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check("one simulated hour of queue and VAD processing allocates less than 4 KiB after warm-up (" + bytes + " bytes)", bytes < 4096);
            var tail = vad.DrainPreRoll();
            Check("pre-roll holds the last eight frames in order after reuse",
                tail.Count == 8 && tail.Select(a => (int)a[0]).SequenceEqual(Enumerable.Range(92, 8)));
            queue.Write(input, 16);
            Check("short buffers retain only valid audio", queue.Read(out frame, out last, 0) && frame.Length == 16);
            queue.Return(frame);
            for (int i = 0; i < 9; i++) queue.Write(input, input.Length);
            bool overflow = false;
            try { queue.Read(out frame, out last, 0); }
            catch (VoiceException) { overflow = true; }
            Check("overrun refuses a partial command", overflow);
            queue.Stop();
            queue.Clear();
        }

        private static void TestManualFinishWithBacklog()
        {
            var capture = new FakeAudioCapture();
            var rec = new ScriptedVoskRecognizer();
            using (var entered = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var ready = new ManualResetEventSlim())
            using (var done = new ManualResetEventSlim())
            {
                int size = 0;
                bool tail = false;
                rec.OnAccept = delegate { entered.Set(); release.Wait(5000); };
                using (var session = new VoiceSession(null, () => capture, (pcm, text, cancel) => {
                    size = pcm.Length;
                    tail = ContainsAmplitudeNear(pcm, 3900, 50) && !ContainsAmplitudeNear(pcm, 6400, 50);
                    return "test";
                }, () => rec, VoiceTimingOptions.Default))
                {
                    session.Status += s => { if (s == "Dinliyorum…") ready.Set(); };
                    session.Finished += () => done.Set();
                    session.Start(false, null);
                    Check("delayed manual recognizer ready", ready.Wait(5000));
                    capture.PushFrames(MakePcmFrame(2100, 40), 1, 0);
                    Check("manual recognizer stalls on first word", entered.Wait(3000));
                    // Alternate syllables so the steady fan filter doesn't deliberately gate this as noise.
                    for (int i = 0; i < 25; i++)
                    {
                        capture.PushFrames(MakePcmFrame(1100, 40), 3, 0);
                        capture.PushFrames(MakePcmFrame(2500, 40), 3, 0);
                    }
                    capture.PushFrames(MakePcmFrame(3900, 40), 5, 0);
                    Check("can finish during model startup", session.Finish() && !session.Finish());
                    capture.PushFrames(MakePcmFrame(6400, 40), 6, 0);
                    release.Set();
                    Check("finish preserves all pre-click audio and excludes later frames",
                        done.Wait(5000) && size == 156 * WaveInCapture.FrameBytes && tail);
                }
            }
        }

        private static void TestManualFinishKeepsSpeechWithDefaultLimits()
        {
            FakeAudioCapture capture = null;
            int capturedBytes = 0;
            string draft = null;
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);
            using (VoiceSession session = new VoiceSession(
                null,
                delegate { capture = new FakeAudioCapture(); return capture; },
                delegate(byte[] pcm, string fallback, CancellationToken cancel) { capturedBytes = pcm.Length; return "bitti"; },
                delegate { return new ScriptedVoskRecognizer(); },
                VoiceTimingOptions.Default))
            {
                session.Status += delegate(string s) { if (s == "Dinliyorum…") ready.Set(); };
                session.Draft += delegate(string d) { draft = d; };
                session.Finished += delegate { finished.Set(); };
                Check("Finish before Start has nothing to keep", !session.Finish());
                session.Start(false, null);
                Check("manual session with default limits listens", ready.Wait(5000));
                capture.PushFrames(MakePcmFrame(0, 40), 4);
                Thread.Sleep(80);
                Check("Finish without speech has nothing to keep", !session.Finish());
                capture.PushFrames(MakePcmFrame(2600, 40), 20);
                capture.PushFrames(MakePcmFrame(0, 40), 30);
                Thread.Sleep(250);
                Check("a 1.2 s pause does not end a manual recording", !finished.IsSet && draft == null);
                Check("Finish accepts recorded speech once", session.Finish() && !session.Finish());
                Check("Finish transcribes without another device frame", finished.Wait(5000) && draft == "bitti");
                Check("default length limit keeps all recorded audio", capturedBytes >= 50 * 1280);
            }
        }

        private static void TestMissingRuntimeReportsErrorAndFinishes()
        {
            string emptyDir = Path.Combine(Path.GetTempPath(), "chibi-empty-voice-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(emptyDir);
            List<string> statuses = new List<string>();
            ManualResetEventSlim finished = new ManualResetEventSlim(false);

            try
            {
                using (VoiceSession session = new VoiceSession(
                    emptyDir,
                    delegate { return new FakeAudioCapture(); },
                    delegate(byte[] pcm, string fallback, CancellationToken cancel) { return fallback; },
                    null,
                    FastTiming()))
                {
                    session.Status += delegate(string s) { lock (statuses) statuses.Add(s); };
                    session.Finished += delegate { finished.Set(); };

                    session.Start(false, null);
                    Check("missing runtime triggers Finished cleanly", finished.Wait(5000));
                }

                Check("missing runtime reports Turkish error status",
                    statuses.Any(s => s.StartsWith("Ses hatası:") && s.Contains("libvosk.dll")));
            }
            finally
            {
                try { Directory.Delete(emptyDir, true); } catch (IOException) { }
            }
        }

        private static void TestLifecycleRapidRestartAndDispose()
        {
            int finishedCount = 0;
            ManualResetEventSlim ready = new ManualResetEventSlim(false);
            ManualResetEventSlim finished = new ManualResetEventSlim(false);
            int captureInstances = 0;
            FakeAudioCapture latestCapture = null;
            List<string> drafts = new List<string>();
            ManualResetEventSlim draftEvent = new ManualResetEventSlim(false);
            ScriptedVoskRecognizer warmRec = new ScriptedVoskRecognizer();

            VoiceSession session = new VoiceSession(
                null,
                delegate
                {
                    Interlocked.Increment(ref captureInstances);
                    FakeAudioCapture cap = new FakeAudioCapture();
                    Volatile.Write(ref latestCapture, cap);
                    return cap;
                },
                delegate(byte[] pcm, string fallback, CancellationToken cancel) { return fallback; },
                delegate { return warmRec; },
                FastTiming());

            session.Status += delegate(string s)
            {
                if (s.StartsWith("Hazır")) ready.Set();
            };
            session.Draft += delegate(string d)
            {
                lock (drafts) drafts.Add(d);
                draftEvent.Set();
            };
            session.Finished += delegate
            {
                Interlocked.Increment(ref finishedCount);
                finished.Set();
            };

            // Stop when already off is a safe no-op.
            session.Stop();
            Check("Stop when idle is a no-op", Volatile.Read(ref finishedCount) == 0);

            // Rapid Start -> Start should supersede without emitting stale Finished,
            // and the NEW session must receive real frames and emit Draft.
            session.Start(true, "Mavi");
            session.Start(true, "Mavi");
            Check("rapid restart reaches Hazır cleanly", ready.Wait(5000));
            Check("superseded session does not fire stale Finished", Volatile.Read(ref finishedCount) == 0);

            FakeAudioCapture activeWarmCap = Volatile.Read(ref latestCapture);
            warmRec.SetNextPartial("mavi", new VoskWordTiming("mavi", 0.04, 0.30, 0.99));
            activeWarmCap.PushFrames(MakePcmFrame(2100, 40), 8);
            activeWarmCap.PushFrames(MakePcmFrame(0, 40), 4);
            warmRec.SetNextPartial("", null);
            warmRec.SetNextFinal("hızlı yeniden başlatma");
            activeWarmCap.PushFrames(MakePcmFrame(4100, 40), 10);
            activeWarmCap.PushFrames(MakePcmFrame(0, 40), 14);
            Check("rapid Start->Start new warm session receives frames and emits Draft",
                draftEvent.Wait(5000) && drafts.Count == 1 && drafts[0] == "hızlı yeniden başlatma");

            session.Stop();
            session.Stop(); // Double Stop is safe.
            Check("Finished fires once on Stop()", finished.Wait(5000) && Volatile.Read(ref finishedCount) == 1);

            session.Dispose();
            session.Dispose(); // Double Dispose is safe.

            bool threwAfterDispose = false;
            try
            {
                session.Start(false, null);
            }
            catch (ObjectDisposedException)
            {
                threwAfterDispose = true;
            }
            Check("Start after Dispose throws ObjectDisposedException", threwAfterDispose);

            // Active worker rapid restart: start session #1, block worker #1 in Decode,
            // call Start() for session #2 while worker #1 is still tearing down,
            // and verify session #2 starts AFTER worker #1 ends, receives real frames, and emits Draft.
            FakeAudioCapture cap1 = null;
            FakeAudioCapture cap2 = null;
            int createdCaptures = 0;
            bool priorDisposedBeforeNewCapture = false;
            bool priorWorkerExitedBeforeNewCapture = false;
            int priorWorkerExited = 0;
            int restartFinishedCount = 0;
            List<string> restartDrafts = new List<string>();
            byte[] newSessionPcm = null;
            int decodeCallIndex = 0;

            ManualResetEventSlim session1Listening = new ManualResetEventSlim(false);
            ManualResetEventSlim session1InDecode = new ManualResetEventSlim(false);
            ManualResetEventSlim session2Listening = new ManualResetEventSlim(false);
            ManualResetEventSlim session2DraftEvent = new ManualResetEventSlim(false);
            ManualResetEventSlim session2Finished = new ManualResetEventSlim(false);

            ScriptedVoskRecognizer rec1 = new ScriptedVoskRecognizer();
            rec1.SetNextFinal("eski oturum");
            ScriptedVoskRecognizer rec2 = new ScriptedVoskRecognizer();
            rec2.SetNextFinal("yeni oturum taslağı");
            int createdRecs = 0;

            using (VoiceSession restartSession = new VoiceSession(
                null,
                delegate
                {
                    int n = Interlocked.Increment(ref createdCaptures);
                    FakeAudioCapture c = new FakeAudioCapture();
                    if (n == 1)
                    {
                        cap1 = c;
                    }
                    else
                    {
                        priorDisposedBeforeNewCapture = cap1 != null && cap1.Stopped && cap1.Disposed;
                        priorWorkerExitedBeforeNewCapture = Volatile.Read(ref priorWorkerExited) == 1;
                        cap2 = c;
                    }
                    return c;
                },
                delegate(byte[] pcm, string fallback, CancellationToken cancel)
                {
                    int idx = Interlocked.Increment(ref decodeCallIndex);
                    if (idx == 1)
                    {
                        session1InDecode.Set();
                        cancel.WaitHandle.WaitOne(5000);
                        Thread.Sleep(60); // Hold prior worker briefly during teardown.
                        Volatile.Write(ref priorWorkerExited, 1);
                        cancel.ThrowIfCancellationRequested();
                        return "stale draft";
                    }
                    newSessionPcm = new byte[pcm.Length];
                    Buffer.BlockCopy(pcm, 0, newSessionPcm, 0, pcm.Length);
                    return "Yeni: " + fallback;
                },
                delegate
                {
                    int r = Interlocked.Increment(ref createdRecs);
                    return r == 1 ? rec1 : rec2;
                },
                FastTiming()))
            {
                int listeningHits = 0;
                restartSession.Status += delegate(string s)
                {
                    if (s == "Dinliyorum…")
                    {
                        int h = Interlocked.Increment(ref listeningHits);
                        if (h == 1) session1Listening.Set();
                        else if (h == 2) session2Listening.Set();
                    }
                };
                restartSession.Draft += delegate(string d)
                {
                    lock (restartDrafts) restartDrafts.Add(d);
                    session2DraftEvent.Set();
                };
                restartSession.Finished += delegate
                {
                    Interlocked.Increment(ref restartFinishedCount);
                    session2Finished.Set();
                };

                restartSession.Start(false, null);
                Check("rapid restart session #1 enters Dinliyorum", session1Listening.Wait(5000));
                cap1.PushFrames(MakePcmFrame(2600, 40), 10);
                cap1.PushFrames(MakePcmFrame(0, 40), 14);
                Check("rapid restart session #1 enters Decode before restart", session1InDecode.Wait(5000));

                // Trigger rapid Stop -> Start while worker #1 is still finishing teardown.
                restartSession.Stop();
                restartSession.Start(false, null);

                Check("rapid restart session #2 enters Dinliyorum after prior worker ends", session2Listening.Wait(5000));
                Check("prior capture disposed and prior worker exited before new session opens capture",
                    priorDisposedBeforeNewCapture && priorWorkerExitedBeforeNewCapture);
                Check("superseded active session #1 emits no stale Finished",
                    Volatile.Read(ref restartFinishedCount) == 0);

                // Push real frames into NEW session's capture and verify it emits Draft!
                cap2.PushFrames(MakePcmFrame(3400, 40), 10);
                cap2.PushFrames(MakePcmFrame(0, 40), 14);

                Check("new session after rapid restart emits Draft from real frames",
                    session2DraftEvent.Wait(5000) &&
                    restartDrafts.Count == 1 &&
                    restartDrafts[0] == "Yeni: yeni oturum taslağı");
                Check("new session after rapid restart decoded its own real PCM frames (3400)",
                    newSessionPcm != null && ContainsAmplitudeNear(newSessionPcm, 3400, 150));
                Check("new session finishes cleanly once after emitting Draft",
                    session2Finished.Wait(5000) && Volatile.Read(ref restartFinishedCount) == 1);
            }
        }

        private static void TestDefaultConstructorBinding()
        {
            // Confirms exact public contract and default constructor wiring to Chibi.Dictation.Decode.
            using (VoiceSession s = new VoiceSession())
            {
                s.Status += delegate(string status) { };
                s.Draft += delegate(string draft) { };
                s.Finished += delegate { };
                s.Stop();
            }
            Check("default VoiceSession() contract compiles and disposes cleanly", true);
        }

        private static VoiceTimingOptions FastTiming()
        {
            VoiceTimingOptions opt = new VoiceTimingOptions();
            opt.EndSilenceMs = 320;
            opt.PostWakeNoSpeechTimeoutMs = 600;
            opt.ManualNoSpeechTimeoutMs = 800;
            opt.MaxUtteranceMs = 6000;
            opt.MaxWakeBurstMs = 3000;
            opt.MinUtteranceSpeechMs = 160;
            return opt;
        }

        private static byte[] MakePcmFrame(short amplitude, int durationMs)
        {
            int samples = (WaveInCapture.SampleRate * durationMs) / 1000;
            byte[] pcm = new byte[samples * 2];
            for (int i = 0; i < samples; i++)
            {
                // Square-ish sine wave at 400 Hz with exact predictable peak amplitude.
                double angle = (2.0 * Math.PI * 400.0 * i) / WaveInCapture.SampleRate;
                short val = (short)(Math.Sin(angle) >= 0 ? amplitude : -amplitude);
                pcm[i * 2] = (byte)(val & 0xFF);
                pcm[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            return pcm;
        }

        private static bool ContainsAmplitudeNear(byte[] pcm, int targetAmplitude, int tolerance)
        {
            if (pcm == null || pcm.Length < 2)
                return false;
            int samples = pcm.Length / 2;
            int hits = 0;
            for (int i = 0; i < samples; i++)
            {
                short s = (short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8));
                int abs = Math.Abs((int)s);
                if (Math.Abs(abs - targetAmplitude) <= tolerance)
                {
                    hits++;
                    if (hits >= 160) // >= 10 ms at 16 kHz
                        return true;
                }
            }
            return false;
        }

        private sealed class FakeAudioCapture : IAudioCapture
        {
            private Action<byte[], int> callback;
            public volatile bool Stopped;
            public volatile bool Disposed;

            public void Start(Action<byte[], int> onFrame)
            {
                callback = onFrame;
                Stopped = false;
            }

            public void PushFrames(byte[] frame, int count)
            {
                PushFrames(frame, count, 5);
            }

            public void PushFrames(byte[] frame, int count, int delayMs)
            {
                Action<byte[], int> cb = callback;
                if (cb == null)
                    return;
                for (int i = 0; i < count; i++)
                {
                    if (Stopped)
                        break;
                    byte[] copy = new byte[frame.Length];
                    Buffer.BlockCopy(frame, 0, copy, 0, frame.Length);
                    cb(copy, copy.Length);
                    if (delayMs > 0)
                        Thread.Sleep(delayMs);
                }
            }

            public void Stop()
            {
                Stopped = true;
            }

            public void Dispose()
            {
                Stopped = true;
                Disposed = true;
            }
        }

        private sealed class ScriptedVoskRecognizer : IVoskRecognizer
        {
            private readonly object sync = new object();
            private string partialText = string.Empty;
            private List<VoskWordTiming> partialWords = new List<VoskWordTiming>();
            private string finalText = string.Empty;
            private int acceptCount;
            private int acceptsSinceReset;
            private int resetCount;
            private long totalBytesAccepted;

            public int TriggerPartialAfterAccepts;
            public Func<long, int, VoskDecodedResult> PartialFactory;
            public Action<byte[], int, int> OnAccept;

            public int AcceptCount
            {
                get { return Volatile.Read(ref acceptCount); }
            }

            public int AcceptsSinceReset
            {
                get { return Volatile.Read(ref acceptsSinceReset); }
            }

            public int ResetCount
            {
                get { return Volatile.Read(ref resetCount); }
            }

            public long TotalBytesAccepted
            {
                get { return Interlocked.Read(ref totalBytesAccepted); }
            }

            public void SetNextPartial(string text, params VoskWordTiming[] words)
            {
                lock (sync)
                {
                    partialText = text ?? string.Empty;
                    partialWords = new List<VoskWordTiming>();
                    if (words != null)
                    {
                        for (int i = 0; i < words.Length; i++)
                        {
                            if (words[i] != null)
                                partialWords.Add(words[i]);
                        }
                    }
                }
            }

            public void SetNextFinal(string text)
            {
                lock (sync)
                {
                    finalText = text ?? string.Empty;
                }
            }

            public int AcceptWaveform(byte[] pcm16Mono, int length)
            {
                Interlocked.Increment(ref acceptCount);
                Interlocked.Increment(ref acceptsSinceReset);
                if (length > 0)
                    Interlocked.Add(ref totalBytesAccepted, length);
                Action<byte[], int, int> cb = OnAccept;
                if (cb != null && pcm16Mono != null && length > 0)
                    cb(pcm16Mono, length, Volatile.Read(ref resetCount));
                return 0;
            }

            public VoskDecodedResult GetResult()
            {
                return new VoskDecodedResult(string.Empty, null);
            }

            public VoskDecodedResult GetPartialResult()
            {
                Func<long, int, VoskDecodedResult> factory = PartialFactory;
                if (factory != null)
                    return factory(Interlocked.Read(ref totalBytesAccepted), Volatile.Read(ref acceptsSinceReset));

                lock (sync)
                {
                    if (TriggerPartialAfterAccepts > 0 && Volatile.Read(ref acceptsSinceReset) < TriggerPartialAfterAccepts)
                        return new VoskDecodedResult(string.Empty, null);

                    return new VoskDecodedResult(partialText, new List<VoskWordTiming>(partialWords));
                }
            }

            public VoskDecodedResult GetFinalResult()
            {
                lock (sync)
                {
                    return new VoskDecodedResult(finalText, null);
                }
            }

            public void Reset()
            {
                Interlocked.Exchange(ref acceptsSinceReset, 0);
                Interlocked.Increment(ref resetCount);
            }

            public void Dispose()
            {
            }
        }
    }
}
