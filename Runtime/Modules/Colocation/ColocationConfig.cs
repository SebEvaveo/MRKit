using System;
using UnityEngine;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Colocation
{
    /// <summary>Module « Colocation » sur la fiche : sa présence (activée) remplace l'ancien « Colocalise ».</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Colocation", sourceAssembly: "GodMode.Kit.Colocation")]
    [Serializable]
    public sealed class ColocationConfig : ModuleConfig
    {
        [Tooltip("Plateau partagé : distance maximale, en mètres, entre la tête de l'hôte et sa table.")]
        [SerializeField, Min(0.1f)] float m_TableReach = 4f;
        [Tooltip("Plateau partagé : secondes entre deux lectures du scan tant que le plateau n'est pas posé (participant qui " +
                 "cherche la table de l'hôte). Une fois posé, le scan n'est relu qu'au réveil, à un recentrage ou à un nouveau scan.")]
        [SerializeField, Min(0.02f)] float m_RescanInterval = 0.4f;
        [Tooltip("Plateau partagé : hauteur du plateau au-dessus du dessus de table, en mètres.")]
        [SerializeField] float m_BoardHeight = 0.005f;
        [Tooltip("Plateau partagé : distance, en mètres, d'un coin de table sous laquelle un pincement prend ce coin " +
                 "(cap donné en pinçant deux coins du bord du présentateur).")]
        [SerializeField, Min(0.01f)] float m_CornerSnap = 0.3f;
        [Tooltip("Plateau partagé : cible posée sur chaque coin de la table pour donner le cap (prefab avec un PoiPoint, " +
                 "ex. Kit/Poi/Prefabs/PF_PoiPoint). Vide : pincer les coins de la table nue.")]
        [SerializeField] UnityEngine.GameObject m_CornerTarget;
        [Tooltip("Plateau partagé : échelle des cibles de coin.")]
        [SerializeField, Min(0.01f)] float m_CornerTargetScale = 1f;
        [Tooltip("Réveil ou recentrage : secondes laissées au runtime pour remettre la pièce scannée avant de reposer le plateau.")]
        [SerializeField, Min(0f)] float m_RecheckDelay = 1f;
        [Tooltip("Réveil ou recentrage : secondes pendant lesquelles le plateau reposé suit encore sa boîte de table.")]
        [SerializeField, Min(0f)] float m_FollowAfterWake = 10f;

        /// <summary>Réglages d'exécution ; couleur des cibles de coin = couleur primaire de l'XP.</summary>
        public ColocationSettings ToSettings(UnityEngine.Color cornerColor) => new()
        {
            TableReach = m_TableReach,
            RescanInterval = m_RescanInterval,
            BoardHeight = m_BoardHeight,
            CornerSnap = m_CornerSnap,
            CornerTarget = m_CornerTarget,
            CornerTargetScale = m_CornerTargetScale,
            CornerColor = cornerColor,
            RecheckDelay = m_RecheckDelay,
            FollowAfterWake = m_FollowAfterWake,
        };

        public override string ModuleId => ColocationModule.ModuleId;
        public override int CurrentVersion => 1;

        public override IMRModule CreateModule() => new ColocationModule(this);
    }
}
