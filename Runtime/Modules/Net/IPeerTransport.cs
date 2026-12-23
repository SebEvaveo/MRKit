using System;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// A <see cref="IPeerLink"/> that can be started as host or client, stopped and pumped once per frame:
    /// <see cref="LanLink"/> (local Wi-Fi) or <c>AwarePeerLink</c> (Wi-Fi Aware).
    /// </summary>
    public interface IPeerTransport : IPeerLink, IDisposable
    {
        void StartHost();

        void StartClient();

        void Stop();

        /// <summary>Call once per frame, before ticking the session.</summary>
        void Pump();
    }

    /// <summary>How an XP reaches the other headsets.</summary>
    public enum XpTransport
    {
        /// <summary>Local Wi-Fi. (Wi-Fi Aware, once the fallback off a network, is gone from recent headsets.)</summary>
        Auto,
        LocalWifi,
        WifiAware,
    }
}
