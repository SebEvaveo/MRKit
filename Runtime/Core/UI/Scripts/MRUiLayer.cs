using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Garde toute la hiérarchie de cet objet sur son calque (ex. UI), y compris ce qui est créé au runtime (Kit, tiré
    /// d'Egypte le 2026-12-08 ; là-bas les touches 3D <see cref="MRKey"/>, prefab du Kit sur le calque Default, sortaient
    /// dans la passe du décor au lieu de la passe UI).
    /// Les touches sont recalées à chaque image (avant le rendu de l'image où elles apparaissent), le reste toutes les
    /// <see cref="m_ScanInterval"/> s. Les rayons du rig visent Default + UI : l'interaction ne change pas.
    /// </summary>
    public sealed class MRUiLayer : MonoBehaviour
    {
        [SerializeField, Min(0.05f), Tooltip("Intervalle (s) du recalage de tous les renderers de la hiérarchie.")]
        float m_ScanInterval = 0.5f;

        readonly List<Renderer> m_Renderers = new List<Renderer>();
        float m_NextScan;

        void LateUpdate()
        {
            int layer = gameObject.layer;
            foreach (var key in MRKey.All)
                if (key != null && key.gameObject.layer != layer && key.transform.IsChildOf(transform))
                    SetLayer(key.transform, layer);

            if (Time.unscaledTime < m_NextScan) return;
            m_NextScan = Time.unscaledTime + m_ScanInterval;
            GetComponentsInChildren(true, m_Renderers);
            foreach (var r in m_Renderers)
                if (r != null && r.gameObject.layer != layer)
                    r.gameObject.layer = layer;
        }

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }
    }
}
