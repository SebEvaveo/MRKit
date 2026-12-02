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
        /// <summary>Local Wi-Fi when the headset is on a network (or in the Editor), else Wi-Fi Aware.</summary>
        Auto,
        LocalWifi,
        WifiAware,
    }
}
