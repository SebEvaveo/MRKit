using System;
using System.Collections.Generic;
using Evaveo.MRKit.Flow;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Racine d'une maquette Plateau 3D (Kit, 2026-12-01 ; doc : <c>docs/kit/plateau3d.md</c>). Lit la carte du kit
    /// (<c>carte.json</c>, en TextAsset), retrouve les ancrages de la maquette par leur nom (<c>Anchor_&lt;Id&gt;</c>) et
    /// montre l'état de chacun à l'époque courante (<see cref="AnchorView"/>). Le curseur d'époques est partagé entre
    /// les casques par une clé de l'état partagé (<see cref="Bind"/>) ; sans contexte, il reste local.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CarteBoard : MonoBehaviour, Evaveo.MRKit.Core.Modules.ILightmapKeyPreview
    {
        [Tooltip("carte.json du kit Plateau 3D (copie dans Content/ de l'XP).")]
        [SerializeField] TextAsset m_Carte;
        [Tooltip("Époque montrée au démarrage (id de la carte) ; vide = la première.")]
        [SerializeField] string m_StartEpoch = "";
        [Tooltip("Clé de l'état partagé qui porte l'époque courante.")]
        [SerializeField] string m_StateKey = "p3d.epoch";
        [Tooltip("Chantier : fraction de la hauteur des murs montrée.")]
        [Range(0.1f, 1f)] [SerializeField] float m_ChantierHeight = 0.5f;
        [Tooltip("Abandon : teinte multipliée sur les pièces visibles.")]
        [SerializeField] Color m_DirtyTint = new(0.72f, 0.68f, 0.6f, 1f);
        [Tooltip("Vestige : teinte multipliée sur les pièces visibles.")]
        [SerializeField] Color m_RuinTint = new(0.62f, 0.62f, 0.62f, 1f);
        [Tooltip("Kit d'échafaudages posé sur un ancrage en chantier (facultatif).")]
        [SerializeField] GameObject m_ScaffoldPrefab;

        Carte m_Data;
        readonly Dictionary<string, AnchorView> m_Views = new();
        readonly List<EpochFilter> m_Filters = new();
        XpContext m_Context;
        string m_Next;    // époque demandée, montrée quand la ville est repliée (EpochWave)

        public Carte Data => m_Data ??= Load();
        public string Epoch { get; private set; }
        public int EpochIndex => Data == null ? -1 : Data.EpochIndex(Epoch);
        public IReadOnlyList<Carte.Epoch> Epochs => Data?.Epochs ?? (IReadOnlyList<Carte.Epoch>)Array.Empty<Carte.Epoch>();
        /// <summary>Ancrages de la carte absents de la maquette (rempli par <see cref="Collect"/>).</summary>
        public readonly List<string> Missing = new();

        /// <summary>L'époque montrée a changé (id).</summary>
        public event Action<string> EpochChanged;

        // Lumière cuite par époque (Kit Lighting, LightmapVariantDriver) : la clé est l'id de l'époque, dans l'ordre de la carte.
        string Evaveo.MRKit.Core.Modules.ILightmapKeySource.LightmapKey => Epoch;
        IReadOnlyList<string> Evaveo.MRKit.Core.Modules.ILightmapKeySource.LightmapKeyOrder
        {
            get
            {
                var ids = new List<string>(Epochs.Count);
                foreach (var e in Epochs) ids.Add(e.Id);
                return ids;
            }
        }
        void Evaveo.MRKit.Core.Modules.ILightmapKeyPreview.ShowLightmapKey(string key) => ShowEpoch(key);

        event Action<string> Evaveo.MRKit.Core.Modules.ILightmapKeySource.LightmapKeyChanged
        {
            add => EpochChanged += value;
            remove => EpochChanged -= value;
        }

        Carte Load()
        {
            if (m_Carte == null)
            {
                Debug.LogWarning($"[Plateau3D] {name} : pas de carte.", this);
                return null;
            }
            var c = Carte.Parse(m_Carte.text);
            foreach (var p in c.Problems) Debug.LogWarning($"[Plateau3D] carte {c.Id} : {p}", this);
            return c;
        }

        void Awake() => Collect();

        void Start()
        {
            if (string.IsNullOrEmpty(Epoch) && Data != null && Data.Epochs.Count > 0)
                ShowEpoch(Data.EpochIndex(m_StartEpoch) >= 0 ? m_StartEpoch : Data.Epochs[0].Id);
        }

        void OnDestroy() => Bind(null);

        /// <summary>Retrouve les ancrages de la maquette (objets <c>Anchor_&lt;Id&gt;</c>).</summary>
        public void Collect()
        {
            m_Views.Clear();
            Missing.Clear();
            m_Filters.Clear();
            GetComponentsInChildren(true, m_Filters);
            if (Data == null) return;
            var byName = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Anchor_", StringComparison.Ordinal) && !byName.ContainsKey(t.name))
                    byName.Add(t.name, t);
            foreach (var a in Data.Anchors)
            {
                if (!byName.TryGetValue(AnchorNames.AnchorObject(a.Id), out var t))
                {
                    Missing.Add(a.Id);
                    continue;
                }
                var v = t.GetComponent<AnchorView>();
                if (v == null) v = t.gameObject.AddComponent<AnchorView>();
                v.AnchorId = a.Id;
                v.Collect();
                m_Views[a.Id] = v;
            }
        }

        /// <summary>
        /// Une vue d'ancrage gardée a été détruite (revert de prefab, Undo dans l'Editor) : les ancrages sont à relire.
        /// </summary>
        bool HasDestroyedView()
        {
            foreach (var v in m_Views.Values)
                if (v == null) return true;
            return false;
        }

        /// <summary>
        /// Montre une époque ici seulement (sans passer par l'état partagé). Avec un <see cref="EpochWave"/> à côté, en
        /// Play, elle n'est montrée (et <see cref="EpochChanged"/> levé) qu'une fois l'ancienne ville repliée.
        /// </summary>
        public void ShowEpoch(string epochId)
        {
            if (Data == null || Data.EpochIndex(epochId) < 0) return;
            if (Application.isPlaying && !string.IsNullOrEmpty(Epoch) && (m_Next ?? Epoch) != epochId &&
                TryGetComponent<EpochWave>(out var wave) && wave.isActiveAndEnabled)
            {
                m_Next = epochId;
                wave.Run(ShowNext);
                return;
            }
            if (m_Next == null) ShowNow(epochId);
        }

        void ShowNext()
        {
            var next = m_Next;
            m_Next = null;
            if (next != null && this != null) ShowNow(next);
        }

        void ShowNow(string epochId)
        {
            if (m_Views.Count == 0 || HasDestroyedView()) Collect();
            Epoch = epochId;
            foreach (var kv in m_Views)
            {
                var s = Data.StateOf(kv.Key, epochId);
                kv.Value.Apply(s, AnchorStates.Look(s, m_ChantierHeight), m_DirtyTint, m_RuinTint, m_ScaffoldPrefab);
            }
            foreach (var f in m_Filters)
                if (f != null) f.gameObject.SetActive(f.VisibleAt(epochId));
            EpochChanged?.Invoke(epochId);
        }

        /// <summary>Demande une époque : à tous les casques si un contexte est lié (l'hôte décide), sinon ici.</summary>
        public void RequestEpoch(string epochId)
        {
            if (m_Context != null) m_Context.Request(m_StateKey, epochId);
            else ShowEpoch(epochId);
        }

        public void Step(int delta)
        {
            if (Data == null || Data.Epochs.Count == 0) return;
            var i = Mathf.Clamp(EpochIndex + delta, 0, Data.Epochs.Count - 1);
            RequestEpoch(Data.Epochs[i].Id);
        }

        /// <summary>Lie le curseur à l'état partagé de l'XP (null pour délier).</summary>
        public void Bind(XpContext ctx)
        {
            if (m_Context != null) m_Context.StateChanged -= OnState;
            m_Context = ctx;
            if (m_Context == null) return;
            m_Context.StateChanged += OnState;
            // un casque qui arrive en cours de séance prend l'époque déjà choisie
            var state = m_Context.SharedState;
            if (state != null && state.TryGet(m_StateKey, out var current) && Data != null && Data.EpochIndex(current) >= 0)
                ShowEpoch(current);
        }

        void OnState(string key, string value)
        {
            if (key == m_StateKey && value != (m_Next ?? Epoch)) ShowEpoch(value);
        }
    }
}
