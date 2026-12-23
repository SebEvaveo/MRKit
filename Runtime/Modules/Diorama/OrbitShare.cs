using System;
using System.Collections.Generic;
using System.Globalization;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// Relie l'<see cref="OrbitClock"/> du plateau à la session partagée (posé par <see cref="DioramaModule"/>, sans effet
    /// sans horloge ou sans session). Un casque qui vise un astre le dit à tous (<c>orbit.hold.&lt;casque&gt;</c>, avec une
    /// date de fin repoussée tant qu'il vise : un casque qui disparaît ne bloque rien) ; l'hôte arrête ou relance le
    /// système (<c>orbit.pause</c>) et chaque casque en tire la même position des astres.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class OrbitShare : MonoBehaviour
    {
        public const string PauseKey = "orbit.pause";
        public const string HoldPrefix = "orbit.hold.";

        const long k_HoldMs = 3000;
        const long k_RenewMs = 1000;

        ISharedSession m_Session;
        OrbitClock m_Clock;
        string m_HoldKey;
        long m_SaidUntil;
        OrbitPause m_Pause;

        MRContext m_Context;

        public void Bind(MRContext ctx) => m_Context = ctx;

        void Awake() => m_HoldKey = HoldPrefix + Guid.NewGuid().ToString("N").Substring(0, 8);

        void OnEnable() => StartupEvents.ContentStarted += OnContentStarted;

        void OnDisable() => StartupEvents.ContentStarted -= OnContentStarted;

        void OnContentStarted(GameObject host, Transform board)
        {
            if (host == gameObject && board != null)
                m_Clock = board.GetComponentInChildren<OrbitClock>(true);
            m_Context?.TryGet(out m_Session);
        }

        void Update()
        {
            if (m_Clock == null || m_Session == null)
                return;
            var state = m_Session.State;
            if (state == null || !(m_Session.NowMs is { } now))
            {
                m_Clock.Unshare();   // Seul : l'horloge et la pause de ce casque.
                return;
            }

            SayHold(now);
            if (state.TryGet(PauseKey, out var text) && OrbitPause.TryDecode(text, out var shared))
                m_Pause = shared;
            if (m_Session.IsHost)
            {
                var ease = m_Clock.EaseMs;
                var next = AnyHold(state.Entries, now) ? m_Pause.Stop(now, ease) : m_Pause.Resume(now, ease);
                if (!next.Equals(m_Pause))
                {
                    m_Pause = next;
                    m_Session.SetAsHost(PauseKey, next.Encode());
                }
            }
            m_Clock.Share(now, m_Pause);
        }

        void SayHold(long now)
        {
            if (m_Clock.Held)
            {
                if (m_SaidUntil - now > k_HoldMs - k_RenewMs)
                    return;
                m_SaidUntil = now + k_HoldMs;
                Say(m_SaidUntil.ToString(CultureInfo.InvariantCulture));
            }
            else if (m_SaidUntil != 0)
            {
                m_SaidUntil = 0;
                Say("0");
            }
        }

        void Say(string value)
        {
            if (m_Session.IsHost) m_Session.SetAsHost(m_HoldKey, value);
            else m_Session.Request(m_HoldKey, value);
        }

        /// <summary>Un casque au moins vise un astre en ce moment.</summary>
        internal static bool AnyHold(IEnumerable<KeyValuePair<string, string>> entries, long now)
        {
            foreach (var e in entries)
                if (e.Key.StartsWith(HoldPrefix, StringComparison.Ordinal)
                    && long.TryParse(e.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var until) && until > now)
                    return true;
            return false;
        }
    }
}
