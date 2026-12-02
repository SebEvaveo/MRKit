using System.Collections.Generic;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Line-based link between the teacher headset (host) and the student headsets. On a Quest it is
    /// the Wi-Fi Aware (NAN) data path; in the Editor a simulated classroom stands in for it.
    /// </summary>
    public interface IPeerLink
    {
        /// <summary>Peers currently connected, by number (1, 2, 3...). Host side only; a student sees its host as peer 0.</summary>
        IReadOnlyCollection<int> Peers { get; }

        /// <summary>Host: to every student. Student: to the host.</summary>
        void Send(string line);

        /// <summary>Next received line, with the number of the peer it came from.</summary>
        bool TryReceive(out int peer, out string line);
    }
}
