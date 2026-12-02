using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Hands
{
    /// <summary>Réglages du module « Hands.Physics » sur la fiche d'une XP.</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Hands", sourceAssembly: "GodMode.Kit.Hands")]
    [Serializable]
    public sealed class PhysicsHandsConfig : ModuleConfig
    {
        [Tooltip("Mains physiques du Kit (attraper les objets avec les doigts, en plus du pinch / rayon) : " +
                 "glisser ici Packages/com.evaveo.mrkit/Runtime/Modules/Hands/Prefabs/PF_PhysicsHands (ou une variante réglée pour l'XP). Vide : désactivé.")]
        [SerializeField] GameObject m_Prefab;

        public override string ModuleId => PhysicsHandsModule.ModuleId;
        public override int CurrentVersion => 1;
        public GameObject Prefab => m_Prefab;

        public override IMRModule CreateModule() => new PhysicsHandsModule(this);

        public override string Validate() => m_Prefab == null ? "Mains physiques : prefab manquant" : null;
    }
}
