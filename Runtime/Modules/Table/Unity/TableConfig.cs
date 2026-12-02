using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>Réglages du module « Placement.Table » sur la fiche d'une XP.</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Table", sourceAssembly: "GodMode.Kit.Table.Unity")]
    [Serializable]
    public sealed class TableConfig : ModuleConfig
    {
        [Tooltip("En réalité mixte, quand aucune table n'est détectée et que l'élève choisit « Table virtuelle » : ce " +
                 "prefab de table est posé sous le plateau (pivot au sol, dessus à Table Height). Vide = plateau seul, comme avant.")]
        [SerializeField] GameObject m_FallbackTable;

        [Tooltip("Hauteur du dessus de la table de repli au-dessus de son pivot, en mètres (PF_Table : 0,75).")]
        [SerializeField, Min(0f)] float m_FallbackTableHeight = 0.75f;
        [Tooltip("Secondes d'attente d'une table scannée avant de proposer un nouveau scan / le plateau devant.")]
        [SerializeField, Min(0.1f)] float m_SearchSeconds = 6f;

        public override string ModuleId => TableModule.ModuleId;
        public override int CurrentVersion => 1;
        public GameObject FallbackTable => m_FallbackTable;
        public float FallbackTableHeight => m_FallbackTableHeight;
        public float SearchSeconds => m_SearchSeconds;

        public override IMRModule CreateModule() => new TableModule(this);
    }
}
