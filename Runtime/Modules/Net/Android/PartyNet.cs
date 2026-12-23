using System;
using System.Collections.Generic;
using System.Globalization;
using Evaveo.MRKit.Core;
using UnityEngine;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// <see cref="IPartyNet"/> du casque : la liste des parties (<see cref="PartyBrowser"/>) et la session
    /// (<see cref="NetSession"/>). Le casque qui guide retient sa partie : relancé, il la rejoint puis reprend la main.
    /// </summary>
    public sealed class PartyNet : IPartyNet, IDisposable
    {
        const string k_GuidedParty = "mrkit.party.guided";

        readonly NetSession m_Session;
        readonly PartyBrowser m_Browser;
        float m_NextCheck;
        bool m_Online;

        public PartyNet(string xpId, NetSession session)
        {
            m_Session = session;
            m_Browser = new PartyBrowser(xpId);
        }

        /// <summary>Relu une fois par seconde : la question est posée à chaque image, et la réponse parcourt les interfaces réseau.</summary>
        public bool Online
        {
            get
            {
                if (Application.isEditor || !Discovers)
                    return true;
                if (Time.unscaledTime >= m_NextCheck)
                {
                    m_NextCheck = Time.unscaledTime + 1f;
                    m_Online = LocalWifi.IsOnNetwork(out _);
                }
                return m_Online;
            }
        }

        public bool Discovers => m_Session.Transport != XpTransport.WifiAware;

        public IReadOnlyList<PartyInfo> Parties => m_Browser.Parties;

        public bool Joined => m_Session.Joined;

        public int Headsets => m_Session.Headsets;

        public bool Guide { get => m_Session.Guide; set => m_Session.Guide = value; }

        public void Browse(bool on)
        {
            if (!Discovers)
                return;
            if (on)
            {
                LocalWifi.HoldMulticast(true);   // Sans lui, Android filtre les balises.
                m_Browser.Start();
                return;
            }
            m_Browser.Stop();
            if (m_Session.Role == Core.Modules.NetRole.Solo)
                LocalWifi.HoldMulticast(false);
        }

        public void Create(PartyTag party) => m_Session.Open(party);

        public void Join(PartyTag party) =>
            m_Session.Join(party, PlayerPrefs.GetString(k_GuidedParty, string.Empty) == Key(party.Id));

        public void JoinOrCreate() => m_Session.Start(Core.Modules.NetRole.Searching);

        public void Launched()
        {
            m_Session.Started = true;
            if (m_Session.Guide)
                PlayerPrefs.SetString(k_GuidedParty, Key(m_Session.Party.Id));
            else
                PlayerPrefs.DeleteKey(k_GuidedParty);
            PlayerPrefs.Save();
        }

        public void Leave() => m_Session.Leave();

        public void Dispose() => m_Browser.Dispose();

        static string Key(long id) => id.ToString(CultureInfo.InvariantCulture);
    }
}
