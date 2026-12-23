using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Chibi
{
    /// <summary>
    /// Represents a single timed word returned by Vosk when word timestamps are enabled.
    /// </summary>
    internal sealed class VoskWordTiming
    {
        public string Word { get; private set; }
        public double Start { get; private set; }
        public double End { get; private set; }
        public double Confidence { get; private set; }

        public VoskWordTiming(string word, double start, double end, double confidence)
        {
            Word = word ?? string.Empty;
            Start = start;
            End = end;
            Confidence = confidence;
        }
    }

    /// <summary>
    /// Parsed output of Vosk result/partial JSON payloads.
    /// </summary>
    internal sealed class VoskDecodedResult
    {
        public string Text { get; private set; }
        public List<VoskWordTiming> Words { get; private set; }

        public VoskDecodedResult(string text, List<VoskWordTiming> words)
        {
            Text = text ?? string.Empty;
            Words = words ?? new List<VoskWordTiming>();
        }
    }

    /// <summary>
    /// Safe P/Invoke wrapper for Alpha Cephei's libvosk.dll (Windows x64, Cdecl).
    /// Loads libvosk.dll and its sibling MinGW runtime DLLs from the voice folder via LoadLibraryExW.
    /// </summary>
    internal static class VoskNative
    {
        private const uint LoadLibrarySearchDllLoadDir = 0x00000100;
        private const uint LoadLibrarySearchDefaultDirs = 0x00001000;
        private const uint LoadWithAlteredSearchPath = 0x00000008;

        private static readonly object LoadLock = new object();
        private static IntPtr loadedModule = IntPtr.Zero;
        private static string loadedPath = null;

        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string lpLibFileName, IntPtr hFile, uint dwFlags);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_set_log_level(int logLevel);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_model_new(byte[] modelPathUtf8);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_model_free(IntPtr model);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int vosk_model_find_word(IntPtr model, byte[] wordUtf8);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_new(IntPtr model, float sampleRate);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_new_grm(IntPtr model, float sampleRate, byte[] grammarUtf8);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_recognizer_set_max_alternatives(IntPtr recognizer, int maxAlternatives);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_recognizer_set_words(IntPtr recognizer, int words);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_recognizer_set_partial_words(IntPtr recognizer, int partialWords);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int vosk_recognizer_accept_waveform(IntPtr recognizer, byte[] data, int length);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_result(IntPtr recognizer);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_partial_result(IntPtr recognizer);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr vosk_recognizer_final_result(IntPtr recognizer);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_recognizer_reset(IntPtr recognizer);

        [DllImport("libvosk.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void vosk_recognizer_free(IntPtr recognizer);

        public static void EnsureLoaded(string libraryFullPath)
        {
            if (string.IsNullOrWhiteSpace(libraryFullPath))
                throw new VoiceException("libvosk.dll yolu geçersiz.");

            lock (LoadLock)
            {
                if (loadedModule != IntPtr.Zero)
                    return;

                IntPtr handle = LoadLibraryEx(
                    libraryFullPath,
                    IntPtr.Zero,
                    LoadLibrarySearchDllLoadDir | LoadLibrarySearchDefaultDirs);

                if (handle == IntPtr.Zero)
                {
                    handle = LoadLibraryEx(libraryFullPath, IntPtr.Zero, LoadWithAlteredSearchPath);
                }

                if (handle == IntPtr.Zero)
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new VoiceException(
                        "Vosk kütüphanesi (libvosk.dll) yüklenemedi (Win32 hata kodu: " + err + ").");
                }

                loadedModule = handle;
                loadedPath = libraryFullPath;

                try
                {
                    vosk_set_log_level(-1);
                }
                catch (Exception ex)
                {
                    throw new VoiceException("Vosk başlangıç çağrısı başarısız oldu.", ex);
                }
            }
        }

        public static string LoadedLibraryPath
        {
            get
            {
                lock (LoadLock)
                {
                    return loadedPath;
                }
            }
        }

        public static byte[] ToUtf8NullTerminated(string text)
        {
            if (text == null)
                return new byte[] { 0 };
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            byte[] result = new byte[utf8.Length + 1];
            Buffer.BlockCopy(utf8, 0, result, 0, utf8.Length);
            return result;
        }

        public static string PtrToUtf8String(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero)
                return string.Empty;

            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0)
            {
                len++;
            }

            if (len == 0)
                return string.Empty;

            byte[] buffer = new byte[len];
            Marshal.Copy(ptr, buffer, 0, len);
            return Encoding.UTF8.GetString(buffer);
        }

        public static VoskDecodedResult ParseResultJson(string json, bool isPartial)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new VoskDecodedResult(string.Empty, null);

            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                IDictionary<string, object> root = serializer.DeserializeObject(json) as IDictionary<string, object>;
                if (root == null)
                    return new VoskDecodedResult(string.Empty, null);

                string textKey = isPartial ? "partial" : "text";
                string text = ReadString(root, textKey);

                string wordsKey = isPartial ? "partial_result" : "result";
                List<VoskWordTiming> words = new List<VoskWordTiming>();
                object rawList;
                if (root.TryGetValue(wordsKey, out rawList) && rawList is IEnumerable)
                {
                    foreach (object item in (IEnumerable)rawList)
                    {
                        IDictionary<string, object> dict = item as IDictionary<string, object>;
                        if (dict == null)
                            continue;
                        string w = ReadString(dict, "word");
                        double start = ReadDouble(dict, "start");
                        double end = ReadDouble(dict, "end");
                        double conf = ReadDouble(dict, "conf");
                        if (!string.IsNullOrEmpty(w))
                            words.Add(new VoskWordTiming(w, start, end, conf));
                    }
                }

                return new VoskDecodedResult(text, words);
            }
            catch (ArgumentException)
            {
                return new VoskDecodedResult(string.Empty, null);
            }
            catch (InvalidOperationException)
            {
                return new VoskDecodedResult(string.Empty, null);
            }
        }

        private static string ReadString(IDictionary<string, object> dict, string key)
        {
            object value;
            if (dict.TryGetValue(key, out value) && value != null)
                return value.ToString();
            return string.Empty;
        }

        private static double ReadDouble(IDictionary<string, object> dict, string key)
        {
            object value;
            if (!dict.TryGetValue(key, out value) || value == null)
                return 0.0;
            try
            {
                return Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                return 0.0;
            }
            catch (InvalidCastException)
            {
                return 0.0;
            }
        }
    }

    /// <summary>
    /// Owns a native VoskModel pointer with guaranteed cleanup.
    /// </summary>
    internal sealed class VoskModelHandle : IDisposable
    {
        private IntPtr handle;

        public VoskModelHandle(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new VoiceException("Vosk model klasörü belirtilmedi.");

            IntPtr ptr = VoskNative.vosk_model_new(VoskNative.ToUtf8NullTerminated(modelDirectory));
            if (ptr == IntPtr.Zero)
                throw new VoiceException("Vosk Türkçe modeli yüklenemedi: " + modelDirectory);

            handle = ptr;
        }

        public IntPtr Handle
        {
            get
            {
                IntPtr current = handle;
                if (current == IntPtr.Zero)
                    throw new ObjectDisposedException("VoskModelHandle");
                return current;
            }
        }

        public bool HasWord(string normalizedWord)
        {
            if (string.IsNullOrWhiteSpace(normalizedWord))
                return false;
            return VoskNative.vosk_model_find_word(Handle, VoskNative.ToUtf8NullTerminated(normalizedWord)) >= 0;
        }

        public void Dispose()
        {
            Release();
            GC.SuppressFinalize(this);
        }

        ~VoskModelHandle()
        {
            Release();
        }

        private void Release()
        {
            IntPtr ptr = Interlocked.Exchange(ref handle, IntPtr.Zero);
            if (ptr != IntPtr.Zero)
            {
                VoskNative.vosk_model_free(ptr);
            }
        }
    }

    /// <summary>
    /// Minimal recognizer interface so VoiceSession's wake/capture state machine can be
    /// verified deterministically alongside real libvosk.dll integration tests.
    /// </summary>
    internal interface IVoskRecognizer : IDisposable
    {
        int AcceptWaveform(byte[] pcm16Mono, int length);
        VoskDecodedResult GetResult();
        VoskDecodedResult GetPartialResult();
        VoskDecodedResult GetFinalResult();
        void Reset();
    }

    /// <summary>
    /// Owns a native VoskRecognizer pointer with guaranteed cleanup.
    /// </summary>
    internal sealed class VoskRecognizerHandle : IVoskRecognizer
    {
        private IntPtr handle;

        public VoskRecognizerHandle(VoskModelHandle model, float sampleRate, bool enableWordTimings)
            : this(model, sampleRate, null, enableWordTimings)
        {
        }

        public VoskRecognizerHandle(VoskModelHandle model, float sampleRate, string grammarJson, bool enableWordTimings)
        {
            if (model == null)
                throw new ArgumentNullException("model");

            IntPtr ptr;
            if (!string.IsNullOrWhiteSpace(grammarJson))
            {
                ptr = VoskNative.vosk_recognizer_new_grm(
                    model.Handle,
                    sampleRate,
                    VoskNative.ToUtf8NullTerminated(grammarJson));
            }
            else
            {
                ptr = VoskNative.vosk_recognizer_new(model.Handle, sampleRate);
            }

            if (ptr == IntPtr.Zero)
                throw new VoiceException("Vosk tanıyıcı oluşturulamadı.");

            handle = ptr;

            if (enableWordTimings)
            {
                VoskNative.vosk_recognizer_set_words(handle, 1);
                VoskNative.vosk_recognizer_set_partial_words(handle, 1);
            }
        }

        public int AcceptWaveform(byte[] pcm16Mono, int length)
        {
            IntPtr ptr = EnsureValid();
            if (pcm16Mono == null || length <= 0)
                return 0;
            return VoskNative.vosk_recognizer_accept_waveform(ptr, pcm16Mono, length);
        }

        public VoskDecodedResult GetResult()
        {
            IntPtr ptr = EnsureValid();
            string json = VoskNative.PtrToUtf8String(VoskNative.vosk_recognizer_result(ptr));
            return VoskNative.ParseResultJson(json, false);
        }

        public VoskDecodedResult GetPartialResult()
        {
            IntPtr ptr = EnsureValid();
            string json = VoskNative.PtrToUtf8String(VoskNative.vosk_recognizer_partial_result(ptr));
            return VoskNative.ParseResultJson(json, true);
        }

        public VoskDecodedResult GetFinalResult()
        {
            IntPtr ptr = EnsureValid();
            string json = VoskNative.PtrToUtf8String(VoskNative.vosk_recognizer_final_result(ptr));
            return VoskNative.ParseResultJson(json, false);
        }

        public void Reset()
        {
            IntPtr ptr = EnsureValid();
            VoskNative.vosk_recognizer_reset(ptr);
        }

        public void Dispose()
        {
            Release();
            GC.SuppressFinalize(this);
        }

        ~VoskRecognizerHandle()
        {
            Release();
        }

        private IntPtr EnsureValid()
        {
            IntPtr current = handle;
            if (current == IntPtr.Zero)
                throw new ObjectDisposedException("VoskRecognizerHandle");
            return current;
        }

        private void Release()
        {
            IntPtr ptr = Interlocked.Exchange(ref handle, IntPtr.Zero);
            if (ptr != IntPtr.Zero)
            {
                VoskNative.vosk_recognizer_free(ptr);
            }
        }
    }
}
