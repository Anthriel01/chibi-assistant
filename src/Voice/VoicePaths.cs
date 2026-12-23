using System;
using System.Collections.Generic;
using System.IO;

namespace Chibi
{
    /// <summary>
    /// Locates the offline Vosk native runtime (libvosk.dll) and Turkish speech model.
    /// Default layout is "voice" next to the application executable (build\voice).
    /// </summary>
    internal sealed class VoicePaths
    {
        public string VoiceDirectory { get; private set; }
        public string LibraryPath { get; private set; }
        public string ModelDirectory { get; private set; }

        private VoicePaths(string voiceDirectory, string libraryPath, string modelDirectory)
        {
            VoiceDirectory = voiceDirectory;
            LibraryPath = libraryPath;
            ModelDirectory = modelDirectory;
        }

        public static VoicePaths Resolve(string overrideDirectory)
        {
            List<string> candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(overrideDirectory))
            {
                candidates.Add(Path.GetFullPath(overrideDirectory));
            }
            else
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                    candidates.Add(Path.Combine(baseDir, "voice"));
                    candidates.Add(Path.Combine(baseDir, "build", "voice"));
                }
            }

            string foundVoiceDir = null;
            string foundDll = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                string dir = candidates[i];
                string dll = Path.Combine(dir, "libvosk.dll");
                if (File.Exists(dll))
                {
                    foundVoiceDir = dir;
                    foundDll = dll;
                    break;
                }
            }

            if (foundDll == null)
            {
                throw new VoiceException(
                    "Vosk ses motoru (libvosk.dll) bulunamadı. Kurulum için scripts\\setup-voice.ps1 betiğini çalıştırın.");
            }

            string modelDir = FindModelDirectory(foundVoiceDir);
            if (modelDir == null)
            {
                throw new VoiceException(
                    "Vosk Türkçe ses modeli bulunamadı. Kurulum için scripts\\setup-voice.ps1 betiğini çalıştırın.");
            }

            return new VoicePaths(foundVoiceDir, foundDll, modelDir);
        }

        private static string FindModelDirectory(string voiceDir)
        {
            string[] preferred = new string[]
            {
                Path.Combine(voiceDir, "model"),
                Path.Combine(voiceDir, "vosk-model-small-tr-0.3")
            };

            for (int i = 0; i < preferred.Length; i++)
            {
                if (LooksLikeVoskModel(preferred[i]))
                    return preferred[i];
            }

            if (Directory.Exists(voiceDir))
            {
                string[] subDirs = Directory.GetDirectories(voiceDir);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    if (LooksLikeVoskModel(subDirs[i]))
                        return subDirs[i];
                }
            }

            return null;
        }

        private static bool LooksLikeVoskModel(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return false;
            return File.Exists(Path.Combine(dir, "final.mdl")) ||
                   File.Exists(Path.Combine(dir, "am", "final.mdl"));
        }
    }
}
