using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Pipeline de rendu propre à une XP, appliqué en Play (Kit, 2026-11-10) : à l'activation, le niveau de qualité
    /// courant passe sur <see cref="m_Pipeline"/> ; à la désactivation (sortie de Play, scène déchargée), l'ancien
    /// revient. Rien hors Play : les réglages du projet ne sont jamais modifiés en Editor.
    /// <para>
    /// Dans un APK, le pipeline de la fiche est déjà posé par <c>XpBuild</c> (champ « Rendu » de l'ExperienceDefinition) : le
    /// composant ne fait alors rien de plus. Il sert surtout aux scènes de travail sans fiche (blocking) et au Play en
    /// Editor. Cas d'usage : les ombres temps réel d'un jour / nuit (résolution, distance, ombres douces) sans faire
    /// payer les autres XP.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RenderPipelineOverride : MonoBehaviour
    {
        [Tooltip("Pipeline à utiliser tant que ce composant est actif (copie de Kit/Settings/URP-Performant).")]
        [SerializeField] RenderPipelineAsset m_Pipeline;

        RenderPipelineAsset m_Previous;
        bool m_Applied;

        public RenderPipelineAsset Pipeline => m_Pipeline;

        void OnEnable()
        {
            if (!Application.isPlaying || m_Pipeline == null || QualitySettings.renderPipeline == m_Pipeline)
                return;
            m_Previous = QualitySettings.renderPipeline;
            QualitySettings.renderPipeline = m_Pipeline;
            m_Applied = true;
        }

        void OnDisable()
        {
            if (!m_Applied)
                return;
            if (QualitySettings.renderPipeline == m_Pipeline)
                QualitySettings.renderPipeline = m_Previous;
            m_Applied = false;
            m_Previous = null;
        }
    }
}
