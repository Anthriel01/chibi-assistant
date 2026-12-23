using System;

namespace Chibi
{
    /// <summary>A T3 failure whose Message is Turkish and ready to show to the user.</summary>
    internal sealed class T3BridgeException : Exception
    {
        /// <summary>
        /// True when the message may already be in the thread. Do not offer a blind "send again" then:
        /// the agent would receive it twice.
        /// </summary>
        public bool MayHaveBeenDelivered { get; private set; }

        public T3BridgeException(string message, bool mayHaveBeenDelivered)
            : this(message, mayHaveBeenDelivered, null)
        {
        }

        public T3BridgeException(string message, bool mayHaveBeenDelivered, Exception inner)
            : base(message, inner)
        {
            MayHaveBeenDelivered = mayHaveBeenDelivered;
        }
    }
}
