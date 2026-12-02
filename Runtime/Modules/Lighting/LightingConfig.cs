using System;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>Réglages du module « Lighting » sur la fiche d'une XP : pipeline de rendu et lightmaps Android.</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Kit.Lighting", sourceAssembly: "GodMode.Kit.Lighting")]
    [Serializable]
    public sealed class LightingConfig : ModuleConfig, IRenderPipelineSource
    {
        public const string Id = "Lighting";

        [Tooltip("Pipeline de rendu propre à l'XP (copie de Kit/Settings/URP-Performant avec ses réglages, ex. ombres temps " +
                 "réel d'un jour / nuit). Vide = pipeline du projet. Appliqué le temps du build puis restauré (XpBuild) ; " +
                 "en Play, le composant RenderPipelineOverride du Kit l'applique dans la scène.")]
        [SerializeField] RenderPipelineAsset m_RenderPipeline;

        [Tooltip("Taille maximale des lightmaps du plateau sur le casque (l'Editor garde la taille de cuisson).")]
        [SerializeField] int m_LightmapMaxSizeAndroid = 1024;
        [Tooltip("Compression des lightmaps du plateau sur le casque.")]
        [SerializeField] XpLightmapCompression m_LightmapCompressionAndroid = XpLightmapCompression.Astc6x6;
        [Tooltip("Prefab dont l'onglet Éclairage cuit l'éclairage (celui qui porte les lightmaps, en général le plateau " +
                 "imbriqué dans le board). Vide : le choix de l'extension de l'XP, sinon le board lui-même.")]
        [SerializeField] GameObject m_BakePrefab;

        public override string ModuleId => Id;
        public override int CurrentVersion => 1;
        public RenderPipelineAsset RenderPipeline => m_RenderPipeline;
        public int LightmapMaxSizeAndroid => m_LightmapMaxSizeAndroid;
        public XpLightmapCompression LightmapCompressionAndroid => m_LightmapCompressionAndroid;
        public GameObject BakePrefab => m_BakePrefab;

        public override IMRModule CreateModule() => new PassiveModule(Id);
    }
}
