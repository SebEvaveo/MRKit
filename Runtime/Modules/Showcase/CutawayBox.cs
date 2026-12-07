using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.Showcase
{
    /// <summary>
    /// Coupe de Khéops (2026-11-10) : pointer la pyramide la met en surbrillance, la sélectionner (gâchette, pincement
    /// au rayon) ouvre la coupe, une deuxième sélection la referme. La coupe balaie la moitié est de la pyramide et du
    /// rocher jusqu'au plan des couloirs (x ≈ +7,3 m, Histoire.md §4), avec un liseré lumineux qui suit le plan.
    /// <para>
    /// À poser sur l'instance de Khéops (son repère = celui de Histoire.md : origine au centre de la base). Les pièces
    /// (<see cref="m_Parts"/> : pyramide, rocher, bouchons, herse, sarcophage) portent un matériau
    /// <c>GodMode/Egypte/CutawayBox</c> ; vide = toutes les pièces sœurs (même parent) qui l'utilisent. Chaque pièce
    /// reçoit la coupe par MaterialPropertyBlock, avec la couleur de tranche de son premier matériau.
    /// </para>
    /// <para>Valeurs de la boîte en mètres réels, repère de Khéops (x est, y nord, z haut), quelle que soit l'échelle de
    /// la maquette : la boîte suit la transform.</para>
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public sealed class CutawayBox : MonoBehaviour
#if MRKIT_EVABOX
        , Evabox.IEvaboxTakeChannel
#endif

    {

        [Header("Pièces")]
        [Tooltip("Shader de coupe : sans pièces listées, les pièces sœurs qui l'utilisent sont coupées.")]
        [SerializeField] string m_CutShader = "";
        [Tooltip("Repère de la boîte : axes (x, y, z) du repère de coupe exprimés en axes locaux de l'objet. Identité par défaut.")]
        [SerializeField] Vector3 m_FrameX = Vector3.right;
        [SerializeField] Vector3 m_FrameY = Vector3.up;
        [SerializeField] Vector3 m_FrameZ = Vector3.forward;
        [Tooltip("Renderers coupés ensemble. Vide = les pièces sœurs (même parent) qui utilisent le shader de coupe.")]
        [SerializeField] Renderer[] m_Parts = Array.Empty<Renderer>();

        [Tooltip("Objets montrés seulement coupe ouverte (ex. la zone du Big Void).")]
        [SerializeField] GameObject[] m_ShowWhenOpen = Array.Empty<GameObject>();

        [Header("Coupe (m, repère de Khéops)")]
        [Tooltip("Plan de coupe ouvert : x du plan des couloirs (+7,28 à +7,29 m d'après Petrie / Dash), un peu à l'est " +
                 "pour garder le mur ouest des couloirs.")]
        [SerializeField] float m_CutX = 7.0f;

        [Tooltip("Bord est de la boîte retirée : au-delà de la base (115,2 m), en deçà du mur d'enceinte est (130,2 m).")]
        [SerializeField] float m_EastX = 125f;

        [Tooltip("Étendue nord-sud de la boîte retirée (± m).")]
        [SerializeField] float m_HalfNorthSouth = 118f;

        [Tooltip("Bas et haut de la boîte : sous la chambre souterraine (−30,8 m) jusqu'au-dessus de l'apex (146,6 m).")]
        [SerializeField] Vector2 m_BottomTop = new Vector2(-34f, 150f);

        [Header("Animation")]
        [SerializeField, Min(0.05f)] float m_OpenDuration = 1.8f;
        [SerializeField, Min(0.01f)] float m_HoverFade = 0.15f;
        [Tooltip("Liseré pendant le balayage, puis au repos (coupe ouverte).")]
        [SerializeField] Vector2 m_EdgeGlowSweepRest = new Vector2(1.6f, 0.35f);
        [Tooltip("Surbrillance au pointage (0..1).")]
        [SerializeField, Range(0f, 1f)] float m_HighlightAmount = 0.6f;

        static readonly int k_WorldToFrame = Shader.PropertyToID("_CutWorldToFrame");
        static readonly int k_Min = Shader.PropertyToID("_CutMin");
        static readonly int k_Max = Shader.PropertyToID("_CutMax");
        static readonly int k_On = Shader.PropertyToID("_CutOn");
        static readonly int k_Normal = Shader.PropertyToID("_CutNormalWS");
        static readonly int k_Edge = Shader.PropertyToID("_EdgeGlow");
        static readonly int k_Highlight = Shader.PropertyToID("_Highlight");
        static readonly int k_CapColor = Shader.PropertyToID("_CapColor");
        static readonly int k_CapPattern = Shader.PropertyToID("_CapPattern");


        Matrix4x4 LocalToFrame => new Matrix4x4(
            new Vector4(m_FrameX.x, m_FrameY.x, m_FrameZ.x, 0f), new Vector4(m_FrameX.y, m_FrameY.y, m_FrameZ.y, 0f),
            new Vector4(m_FrameX.z, m_FrameY.z, m_FrameZ.z, 0f), new Vector4(0f, 0f, 0f, 1f));

        XRSimpleInteractable m_Interactable;
        MaterialPropertyBlock m_Block;
        Color[] m_CapColors = Array.Empty<Color>();
        float[] m_CapPatterns = Array.Empty<float>();
        bool m_Open;
        float m_OpenAmount;     // 0 fermé .. 1 ouvert (animé)
        float m_HoverAmount;
        bool m_Dirty = true;

        /// <summary>Coupe ouverte (ou en train de s'ouvrir).</summary>
        public bool IsOpen => m_Open;

        /// <summary>Levé à chaque ouverture (true) ou fermeture (false) demandée.</summary>
        public event Action<bool> OpenChanged;

        // prises (Take Recorder d'Evabox, 2026-11-26) : coupe ouverte ou fermee
#if MRKIT_EVABOX
        string m_TakeId;
        public string ChannelId => m_TakeId ??= Evabox.EvaboxTakeChannels.PathId(this);
#endif
        public string CaptureState() => m_Open ? "1" : "0";
        public void ApplyState(string state) => SetOpen(state == "1");

        public void Open() => SetOpen(true);
        public void Close() => SetOpen(false);
        public void Toggle() => SetOpen(!m_Open);

        public void SetOpen(bool open)
        {
            if (m_Open == open)
                return;
            m_Open = open;
            m_Dirty = true;
            OpenChanged?.Invoke(open);
        }

        void Reset()
        {
            if (GetComponent<Collider>() == null && TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
                gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }

        void Awake()
        {
            m_Interactable = GetComponent<XRSimpleInteractable>();
            if (GetComponent<Collider>() == null && TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
            {
                gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                if (m_Interactable.colliders.Count == 0)
                    m_Interactable.colliders.Add(GetComponent<Collider>());
                // l'interactable s'est déjà inscrit sans collider : le réinscrire pour que le rayon le trouve
                if (m_Interactable.enabled)
                {
                    m_Interactable.enabled = false;
                    m_Interactable.enabled = true;
                }
            }
            if (m_Parts == null || m_Parts.Length == 0)
                m_Parts = FindParts();
            m_Block = new MaterialPropertyBlock();
            m_CapColors = new Color[m_Parts.Length];
            m_CapPatterns = new float[m_Parts.Length];
            for (int i = 0; i < m_Parts.Length; i++)
            {
                var mat = m_Parts[i] != null ? m_Parts[i].sharedMaterial : null;
                m_CapColors[i] = mat != null && mat.HasProperty(k_CapColor) ? mat.GetColor(k_CapColor) : Color.gray;
                m_CapPatterns[i] = mat != null && mat.HasProperty(k_CapPattern) ? mat.GetFloat(k_CapPattern) : 2f;
            }
            SetShown(false);
        }

        Renderer[] FindParts()
        {
            var root = transform.parent != null ? transform.parent : transform;
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mat = r.sharedMaterial;
                if (mat != null && mat.shader != null && mat.shader.name == m_CutShader)
                    list.Add(r);
            }
            return list.ToArray();
        }

        void OnEnable()
        {
#if MRKIT_EVABOX
            Evabox.EvaboxTakeChannels.Register(this);
#endif
            if (m_Interactable == null)
                return;
            m_Interactable.selectEntered.AddListener(OnSelect);
            m_Interactable.hoverEntered.AddListener(OnHover);
            m_Interactable.hoverExited.AddListener(OnHover);
        }

        void OnDisable()
        {
#if MRKIT_EVABOX
            Evabox.EvaboxTakeChannels.Unregister(this);
#endif
            if (m_Interactable == null)
                return;
            m_Interactable.selectEntered.RemoveListener(OnSelect);
            m_Interactable.hoverEntered.RemoveListener(OnHover);
            m_Interactable.hoverExited.RemoveListener(OnHover);
        }

        void OnSelect(SelectEnterEventArgs _) => Toggle();

        void OnHover(BaseInteractionEventArgs _) => m_Dirty = true;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            float hoverTarget = m_Interactable != null && m_Interactable.isHovered ? 1f : 0f;
            float openTarget = m_Open ? 1f : 0f;
            bool animating = !Mathf.Approximately(m_HoverAmount, hoverTarget) || !Mathf.Approximately(m_OpenAmount, openTarget);
            m_HoverAmount = Mathf.MoveTowards(m_HoverAmount, hoverTarget, dt / m_HoverFade);
            m_OpenAmount = Mathf.MoveTowards(m_OpenAmount, openTarget, dt / m_OpenDuration);
            // la maquette peut bouger (plateau posé, zoom) : la boîte suit la transform à chaque image tant que la coupe existe
            if (!animating && !m_Dirty && m_OpenAmount <= 0f)
                return;
            m_Dirty = false;
            Apply();
        }

        void Apply()
        {
            float e = m_OpenAmount * m_OpenAmount * (3f - 2f * m_OpenAmount);      // smoothstep
            bool on = m_OpenAmount > 0.001f;
            SetShown(m_OpenAmount > 0.5f);
            var worldToFrame = LocalToFrame * transform.worldToLocalMatrix;
            float cutX = Mathf.Lerp(m_EastX, m_CutX, e);                          // le plan balaie d'est en ouest
            var min = new Vector4(cutX, -m_HalfNorthSouth, m_BottomTop.x, 0f);
            // bord est en deçà du mur d'enceinte (x = 130,2 m) : il garde son rocher sous lui
            var max = new Vector4(m_EastX, m_HalfNorthSouth, m_BottomTop.y, 0f);
            // normale de la tranche (vers la partie retirée : +x du repère = est) en monde
            Vector3 normalWS = transform.TransformDirection(new Vector3(-1f, 0f, 0f)).normalized;
            bool sweeping = m_Open ? m_OpenAmount < 1f : m_OpenAmount > 0f;
            float edge = sweeping ? m_EdgeGlowSweepRest.x : m_EdgeGlowSweepRest.y;
            for (int i = 0; i < m_Parts.Length; i++)
            {
                var r = m_Parts[i];
                if (r == null)
                    continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetMatrix(k_WorldToFrame, worldToFrame);
                m_Block.SetVector(k_Min, min);
                m_Block.SetVector(k_Max, max);
                m_Block.SetFloat(k_On, on ? 1f : 0f);
                m_Block.SetVector(k_Normal, normalWS);
                m_Block.SetFloat(k_Edge, on ? edge : 0f);
                m_Block.SetFloat(k_Highlight, m_HoverAmount * m_HighlightAmount);
                m_Block.SetColor(k_CapColor, m_CapColors[i]);
                m_Block.SetFloat(k_CapPattern, m_CapPatterns[i]);
                r.SetPropertyBlock(m_Block);
            }
        }

        void SetShown(bool shown)
        {
            foreach (var go in m_ShowWhenOpen)
                if (go != null && go.activeSelf != shown)
                    go.SetActive(shown);
        }

        [ContextMenu("Ouvrir / fermer la coupe")]
        void ToggleFromMenu() => Toggle();
    }
}
