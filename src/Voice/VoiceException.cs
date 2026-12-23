using System;

namespace Chibi
{
    /// <summary>
    /// Represents a user-facing offline voice initialization or capture error.
    /// Message is in Turkish and safe to display in the status UI.
    /// </summary>
    internal sealed class VoiceException : Exception
    {
        public VoiceException(string message)
            : base(message)
        {
        }

        public VoiceException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
