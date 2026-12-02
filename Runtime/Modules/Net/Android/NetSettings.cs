using System;
using UnityEngine;

namespace Evaveo.MRKit.Net
{
    /// <summary>Réglages du réseau d'une expérience (repris des champs réseau de <c>XpBootstrap</c>).</summary>
    [Serializable]
    public sealed class NetSettings
    {
        [Tooltip("Auto: local Wi-Fi when the headset is on a network (or in the Editor), else Wi-Fi Aware.")]
        public XpTransport Transport = XpTransport.Auto;

        [Tooltip("Participant: seconds without hearing the host before searching for a new one.")]
        public float HostLostSeconds = 4f;

        [Tooltip("Local Wi-Fi: seconds of silence after which a participant drops its host's connection and " +
                 "looks for a host again (the host sends every second). Also: a host paused that long stops " +
                 "announcing itself.")]
        public float HostSilenceSeconds = 4f;

        [Tooltip("Searching: shortest random wait before taking over as host.")]
        public float MinTakeover = 1f;

        [Tooltip("Searching: longest random wait before taking over as host.")]
        public float MaxTakeover = 3f;
    }
}
