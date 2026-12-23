using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// Anime la <see cref="NetSession"/> du module Net : un pas par frame, fermée avec l'objet porteur. Dit aussi sur la barre
    /// d'état ce qu'un joueur ne peut pas deviner une fois l'XP lancée : la partie n'a pas encore commencé, le Wi-Fi est perdu.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class NetSessionRunner : MonoBehaviour
    {
        /// <summary>État partagé : « 1 » dès que le contenu tourne chez l'hôte.</summary>
        public const string PlayingKey = "party.playing";

        NetSession m_Session;
        PartyNet m_Party;
        StatusModel m_Status;
        bool m_ContentStarted;
        string m_Line;

        public NetSession Session => m_Session;

        public void Bind(NetSession session, PartyNet party = null, StatusModel status = null)
        {
            m_Party?.Dispose();
            m_Session = session;
            m_Party = party;
            m_Status = status;
        }

        void OnEnable() => StartupEvents.ContentStarted += OnContentStarted;

        void OnDisable() => StartupEvents.ContentStarted -= OnContentStarted;

        void OnContentStarted(GameObject host, Transform board)
        {
            if (host == gameObject)
                m_ContentStarted = true;
        }

        void Update()
        {
            if (m_Session == null)
                return;
            m_Session.Tick(Time.deltaTime);
            if (!m_ContentStarted)
                return;
            if (m_Session.Host != null && !Playing(m_Session.Host.State))
                m_Session.Host.Set(PlayingKey, "1");
            Say(Problem());
        }

        string Problem()
        {
            if (m_Session.Role == NetRole.Solo)
                return null;
            if (m_Party != null && !m_Party.Online)
                return PartyTexts.Get("kit.party.wifilost");
            return m_Session.Participant != null && !Playing(m_Session.Participant.State) ? PartyTexts.Get("kit.party.waiting") : null;
        }

        static bool Playing(SharedState state) => state.TryGet(PlayingKey, out var v) && v == "1";

        /// <summary>Notre ligne parmi les notices de la barre (les erreurs de réglage restent).</summary>
        void Say(string line)
        {
            if (line == m_Line || m_Status == null)
                return;
            var lines = new List<string>(m_Status.NoticeLines.Where(l => l != m_Line));
            if (line != null) lines.Add(line);
            m_Line = line;
            m_Status.SetNotice(lines);
        }

        void OnDestroy()
        {
            m_Party?.Dispose();
            m_Session?.Dispose();
        }
    }
}
