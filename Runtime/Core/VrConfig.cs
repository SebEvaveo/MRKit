using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.VR
{
    /// <summary>Réglages du module « VR » (build VR complète) ; dans Core jusqu'au plan 5.</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.VR", sourceAssembly: "GodMode.Kit.Core")]
    [Serializable]
    public sealed class VrConfig : ModuleConfig
    {
        public const string Id = "VR";

        [Tooltip("Pièce virtuelle du build VR (prefab avec un composant VrTable pour poser le plateau, et un sol " +
                 "TeleportationArea). Vide = celle de VRShell (aucune dans le Kit) : plateau devant soi.")]
        [SerializeField] GameObject m_Room;

        public override string ModuleId => Id;
        public override int CurrentVersion => 1;
        public GameObject Room => m_Room;

        public override IMRModule CreateModule() => new PassiveModule(Id);
    }
}
