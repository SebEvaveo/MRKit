using System;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Net
{
    /// <summary>Réglages du module « Net » sur la fiche d'une XP : rôles et délais de la session.</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Net", sourceAssembly: "GodMode.Kit.Net.Android")]
    [Serializable]
    public sealed class NetConfig : ModuleConfig
    {
        [SerializeField] XpRole m_AdminRole = new() { Label = "Présentateur" };
        [SerializeField] XpRole m_ParticipantRole = new() { Label = "Participant" };
        [SerializeField] bool m_SingleRole;

        [Tooltip("Participant: seconds without hearing the host before searching for a new one.")]
        [SerializeField] float m_HostLostSeconds = 4f;

        [Tooltip("Local Wi-Fi: seconds of silence after which a participant drops its host's connection and " +
                 "looks for a host again (the host sends every second). Also: a host paused that long stops " +
                 "announcing itself.")]
        [SerializeField] float m_HostSilenceSeconds = 4f;
        [Tooltip("Auto : Wi-Fi local. Wi-Fi Aware seulement s'il est choisi ici (absent des casques récents, sans liste de parties).")]
        [SerializeField] XpTransport m_Transport = XpTransport.Auto;
        [Tooltip("Recherche : attente aléatoire la plus courte avant de devenir hôte (secondes).")]
        [SerializeField] float m_MinTakeover = 1f;
        [Tooltip("Recherche : attente aléatoire la plus longue avant de devenir hôte (secondes).")]
        [SerializeField] float m_MaxTakeover = 3f;

        public override string ModuleId => NetModule.ModuleId;
        public override int CurrentVersion => 1;
        public XpRole AdminRole => m_AdminRole;
        public XpRole ParticipantRole => m_ParticipantRole;
        public bool SingleRole => m_SingleRole;
        public float HostLostSeconds => m_HostLostSeconds;
        public float HostSilenceSeconds => m_HostSilenceSeconds;
        public XpTransport Transport => m_Transport;
        public float MinTakeover => m_MinTakeover;
        public float MaxTakeover => m_MaxTakeover;

        public override IMRModule CreateModule() => new NetModule(this);

        /// <summary>
        /// The sheet's Net config, <b>enabled or not</b>: an XP with one role keeps its role labels in a disabled Net
        /// module (no network installed). Null when the sheet has none.
        /// </summary>
        public static NetConfig Of(ExperienceDefinition def)
        {
            if (def == null) return null;
            foreach (var m in def.Modules)
                if (m is NetConfig net) return net;
            return null;
        }

        public override string Validate()
        {
            if (string.IsNullOrWhiteSpace(m_AdminRole.Label))
                return "AdminRole: a label is required.";
            if (!m_SingleRole && string.IsNullOrWhiteSpace(m_ParticipantRole.Label))
                return "ParticipantRole: a label is required unless SingleRole is set.";
            return null;
        }
    }
}
