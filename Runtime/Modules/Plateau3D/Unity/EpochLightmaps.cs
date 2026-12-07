using Evaveo.MRKit.Lighting;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Lumière cuite par époque (Kit Plateau3D, 2026-12-07) : à chaque changement d'époque du <see cref="CarteBoard"/>,
    /// montre la variante de <see cref="PrefabLightmaps"/> qui porte l'id de l'époque. Une époque non cuite reprend la
    /// cuisson de la dernière époque cuite avant elle (sinon la première cuite après) : on ne cuit que les époques où
    /// le plateau change. Les variantes se font par <c>LightmapVariantCapture</c> (Kit Lighting, Editor), une cuisson
    /// par époque montrée avec l'aperçu des époques.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EpochLightmaps : MonoBehaviour
    {
        [Tooltip("Maquette dont on suit l'époque (vide = celle de cet objet ou d'un parent).")]
        [SerializeField] CarteBoard m_Board;
        [Tooltip("Lightmaps par époque (vide = celles de cet objet ou d'un parent).")]
        [SerializeField] PrefabLightmaps m_Lightmaps;

        void OnEnable()
        {
            if (m_Board == null) m_Board = GetComponentInParent<CarteBoard>(true);
            if (m_Lightmaps == null) m_Lightmaps = GetComponentInParent<PrefabLightmaps>(true);
            if (m_Board == null || m_Lightmaps == null) return;
            m_Board.EpochChanged += Show;
            if (!string.IsNullOrEmpty(m_Board.Epoch)) Show(m_Board.Epoch);
        }

        void OnDisable()
        {
            if (m_Board != null) m_Board.EpochChanged -= Show;
        }

        void Show(string epochId)
        {
            var key = Pick(epochId);
            if (key != null) m_Lightmaps.UseVariant(key);
        }

        /// <summary>La variante à montrer pour <paramref name="epochId"/> (null si aucune époque n'est cuite).</summary>
        public string Pick(string epochId)
        {
            if (m_Lightmaps == null || m_Board == null) return null;
            if (m_Lightmaps.HasVariant(epochId)) return epochId;
            var epochs = m_Board.Epochs;
            var at = m_Board.Data?.EpochIndex(epochId) ?? -1;
            if (at < 0) return null;
            for (var i = at - 1; i >= 0; i--) if (m_Lightmaps.HasVariant(epochs[i].Id)) return epochs[i].Id;
            for (var i = at + 1; i < epochs.Count; i++) if (m_Lightmaps.HasVariant(epochs[i].Id)) return epochs[i].Id;
            return null;
        }
    }
}
