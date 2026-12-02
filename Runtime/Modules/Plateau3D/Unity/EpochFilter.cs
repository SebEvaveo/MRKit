using System;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Élément de la maquette qui n'est pas un ancrage (tissu urbain, routes, foule…) mais qui dépend de l'époque
    /// (Kit Plateau3D) : visible seulement aux époques listées. Appliqué par le <see cref="CarteBoard"/> parent.
    /// Les époques sont des ids de la carte ; liste vide = toujours visible.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EpochFilter : MonoBehaviour
    {
        [Tooltip("Ids d'époque de la carte où l'objet est visible (vide = toujours).")]
        [SerializeField] string[] m_Epochs = Array.Empty<string>();

        public string[] Epochs { get => m_Epochs; set => m_Epochs = value ?? Array.Empty<string>(); }

        public bool VisibleAt(string epochId) => m_Epochs == null || m_Epochs.Length == 0 || Array.IndexOf(m_Epochs, epochId) >= 0;
    }
}
