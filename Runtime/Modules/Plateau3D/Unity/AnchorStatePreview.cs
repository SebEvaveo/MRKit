using System;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Banc de test du pipeline 3D (Kit Plateau3D) : fige un ancrage dans un état, sans carte ni maquette. À poser sur un
    /// objet qui porte une instance du prefab à tester ; l'état est appliqué au démarrage (Play) ou par <see cref="Apply"/>.
    /// Avec une carte, un identifiant d'ancrage et une époque, l'état est celui que la carte donne à cette époque
    /// (test « comme sur la maquette »). L'époque sert aussi aux <see cref="EpochFilter"/> rangés dans le prefab
    /// (variantes de forme par époque).
    /// </summary>
    public sealed class AnchorStatePreview : MonoBehaviour
    {
        [SerializeField] AnchorState m_State = AnchorState.Actif;
        [Tooltip("Époque (id de la carte) pour les EpochFilter du prefab ; vide = on ne touche pas aux filtres.")]
        [SerializeField] string m_Epoch = "";
        [Tooltip("Facultatif : carte.json. Avec un id d'ancrage et une époque, l'état vient de la carte.")]
        [SerializeField] TextAsset m_Carte;
        [SerializeField] string m_AnchorId = "";
        [Range(0.1f, 1f)] [SerializeField] float m_ChantierHeight = 0.5f;
        [SerializeField] Color m_DirtyTint = new(0.72f, 0.68f, 0.6f, 1f);
        [SerializeField] Color m_RuinTint = new(0.62f, 0.62f, 0.62f, 1f);
        [SerializeField] GameObject m_ScaffoldPrefab;

        public AnchorState State => ResolveState();
        public string Epoch => m_Epoch;

        void Start() => Apply();

        AnchorState ResolveState()
        {
            if (m_Carte == null || string.IsNullOrEmpty(m_AnchorId) || string.IsNullOrEmpty(m_Epoch)) return m_State;
            try { return Carte.Parse(m_Carte.text).StateOf(m_AnchorId, m_Epoch); }
            catch (FormatException) { return m_State; }
        }

        /// <summary>Applique l'état (et l'époque aux filtres). Utilisable hors Play, dans une scène qu'on n'enregistre pas.</summary>
        public void Apply()
        {
            var state = ResolveState();
            if (!string.IsNullOrEmpty(m_Epoch))
                foreach (var f in GetComponentsInChildren<EpochFilter>(true))
                    f.gameObject.SetActive(f.VisibleAt(m_Epoch));
            var v = GetComponent<AnchorView>();
            if (v == null) v = gameObject.AddComponent<AnchorView>();
            v.Collect();
            v.Apply(state, AnchorStates.Look(state, m_ChantierHeight), m_DirtyTint, m_RuinTint, m_ScaffoldPrefab);
        }
    }
}
