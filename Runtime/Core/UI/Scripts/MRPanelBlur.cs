using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Image de la pièce réelle donnée par le casque, pour la flouter derrière les panneaux (l'application n'a pas accès à
    /// la vidéo que le casque ajoute après son rendu). Implémentée par le module du casque (Platform.Meta).
    /// </summary>
    public interface IMRRoomImage
    {
        /// <summary>Appelé au début du rendu d'une caméra. Faux : pas d'image, la pièce reste nette derrière le panneau.</summary>
        /// <param name="worldToCamera">Monde → caméra du casque (x à droite, y en haut, z devant).</param>
        /// <param name="intrinsics">Focale (x, y) et centre (z, w), en fraction de l'image.</param>
        /// <param name="flipY">Image stockée la tête en bas.</param>
        bool TryGet(Camera camera, out Texture image, out Matrix4x4 worldToCamera, out Vector4 intrinsics, out bool flipY);
    }

    /// <summary>
    /// Flou derrière les panneaux UI Toolkit de la scène : maquette, personnages, et la pièce réelle si un
    /// <see cref="IMRRoomImage"/> est posé. Un par scène d'XP ; sans lui (ou désactivé), les panneaux restent en verre lisse.
    /// Coût : la passe n'est ajoutée que si un panneau est dans le champ de la caméra. Elle s'ajoute seule au renderer de la
    /// caméra, rien à régler dans le pipeline.
    /// </summary>
    [DefaultExecutionOrder(110)]   // après MRPanelColliders, qui fixe la taille des panneaux
    [DisallowMultipleComponent]
    public sealed class MRPanelBlur : MonoBehaviour
    {
        [Tooltip("Nombre de réductions de moitié : chaque niveau double le flou.")]
        [SerializeField, Range(1, 4)] int m_Levels = 2;
        [Tooltip("Réglage fin du flou à niveau égal.")]
        [SerializeField, Range(0.5f, 2f)] float m_Spread = 1.2f;
        [Tooltip("Écart entre le flou et la carte (m) : juste derrière elle.")]
        [SerializeField, Range(0.0005f, 0.02f)] float m_Behind = 0.004f;
        [Tooltip("Classes des éléments qui reçoivent un fond flou (cartes des panneaux, bulles).")]
        [SerializeField] string[] m_CardClasses = { "mr-panel", "mr-bubble" };
        [Header("Pièce réelle (Quest 3)")]
        [Tooltip("Distance supposée des murs et des meubles (m) : cale l'image de la caméra derrière le panneau.")]
        [SerializeField, Range(0.5f, 6f)] float m_RoomDistance = 2f;
        [Tooltip("Luminosité de l'image de la caméra, pour l'accorder à la vue du casque.")]
        [SerializeField, Range(0.3f, 2f)] float m_RoomBrightness = 1f;

        /// <summary>Image de la pièce (posée par le module du casque), null : seule la scène virtuelle est floutée.</summary>
        public static IMRRoomImage Room { get; set; }

        static readonly int k_On = Shader.PropertyToID("_MRPanelBlurOn");
        static readonly int k_Card = Shader.PropertyToID("_MRCard");

        sealed class Card
        {
            public UIDocument Document;
            public VisualElement Element;
            public Transform Quad;
            public MeshRenderer Renderer;
        }

        readonly List<Card> m_Cards = new();
        readonly HashSet<UIDocument> m_Known = new();
        readonly Queue<VisualElement> m_Walk = new();
        readonly Plane[] m_Planes = new Plane[6];
        MaterialPropertyBlock m_Block;
        Material m_BlurMaterial, m_CardMaterial;
        BlurPass m_Pass;
        float m_NextScan;

        void OnEnable()
        {
            var blur = Resources.Load<Shader>("MRPanelBlur");
            var card = Resources.Load<Shader>("MRPanelBlurCard");
            if (blur == null || card == null || !blur.isSupported || !card.isSupported)
            {
                enabled = false;
                return;
            }
            m_BlurMaterial = CoreUtils.CreateEngineMaterial(blur);
            m_CardMaterial = CoreUtils.CreateEngineMaterial(card);
            m_Block = new MaterialPropertyBlock();
            m_Pass = new BlurPass(m_BlurMaterial);
            m_NextScan = 0f;
            RenderPipelineManager.beginCameraRendering += OnCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnCamera;
            Shader.SetGlobalFloat(k_On, 0f);
            foreach (var c in m_Cards)
                if (c.Quad != null) Destroy(c.Quad.gameObject);
            m_Cards.Clear();
            m_Known.Clear();
            CoreUtils.Destroy(m_BlurMaterial);
            CoreUtils.Destroy(m_CardMaterial);
        }

        void LateUpdate()
        {
            if (Time.unscaledTime >= m_NextScan)
            {
                m_NextScan = Time.unscaledTime + 0.5f;
                foreach (var d in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                    if (m_Known.Add(d)) m_Cards.Add(new Card { Document = d });
            }
            for (var i = m_Cards.Count - 1; i >= 0; i--)
            {
                var c = m_Cards[i];
                if (c.Document != null)
                {
                    Place(c);
                    continue;
                }
                m_Known.RemoveWhere(d => d == null);
                m_Cards.RemoveAt(i);
            }
        }

        void Place(Card c)
        {
            var root = c.Document.isActiveAndEnabled ? c.Document.rootVisualElement : null;
            if (root?.panel == null)
            {
                Show(c, false);
                return;
            }
            if (c.Element == null || c.Element.panel != root.panel) c.Element = FindCard(root);
            if (c.Element == null || !Visible(c.Element))
            {
                Show(c, false);
                return;
            }
            var unit = root.layout.width > 0f ? root.worldBound.width / root.layout.width : 0f;
            var bound = c.Element.worldBound;   // déjà dans le repère du document (voir MRPanelColliders)
            if (c.Quad == null) Create(c);
            Show(c, true);
            var scale = Mathf.Abs(c.Document.transform.lossyScale.z);
            c.Quad.localPosition = new Vector3(bound.center.x, bound.center.y, scale > 1e-6f ? m_Behind / scale : m_Behind);
            c.Quad.localScale = new Vector3(bound.width, bound.height, 1f);
            var radius = Mathf.Min(c.Element.resolvedStyle.borderTopLeftRadius * unit, 0.5f * Mathf.Min(bound.width, bound.height));
            m_Block.SetVector(k_Card, new Vector4(bound.width, bound.height, radius, 0f));
            c.Renderer.SetPropertyBlock(m_Block);
        }

        static void Show(Card c, bool on)
        {
            if (c.Quad != null && c.Quad.gameObject.activeSelf != on) c.Quad.gameObject.SetActive(on);
        }

        void Create(Card c)
        {
            var go = new GameObject("Panel Blur", typeof(MeshFilter), typeof(MeshRenderer)) { layer = c.Document.gameObject.layer };
            go.transform.SetParent(c.Document.transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            c.Renderer = go.GetComponent<MeshRenderer>();
            c.Renderer.sharedMaterial = m_CardMaterial;
            c.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            c.Renderer.receiveShadows = false;
            c.Renderer.lightProbeUsage = LightProbeUsage.Off;
            c.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            c.Quad = go.transform;
        }

        VisualElement FindCard(VisualElement root)
        {
            m_Walk.Clear();
            m_Walk.Enqueue(root);
            while (m_Walk.Count > 0)
            {
                var e = m_Walk.Dequeue();
                foreach (var cls in m_CardClasses)
                    if (e.ClassListContains(cls)) return e;
                for (var i = 0; i < e.hierarchy.childCount; i++) m_Walk.Enqueue(e.hierarchy[i]);
            }
            return null;
        }

        // Pendant un fondu, le flou apparaît à mi-chemin : la carte est alors assez opaque pour que cela ne se voie pas.
        static bool Visible(VisualElement e)
        {
            var b = e.worldBound;
            if (float.IsNaN(b.width) || float.IsNaN(b.height) || b.width <= 0f || b.height <= 0f) return false;
            var opacity = 1f;
            for (var p = e; p != null; p = p.hierarchy.parent)
            {
                if (p.resolvedStyle.display == DisplayStyle.None || !p.visible) return false;
                opacity *= p.resolvedStyle.opacity;
            }
            return opacity > 0.5f;
        }

        void OnCamera(ScriptableRenderContext context, Camera cam)
        {
            var on = cam.cameraType == CameraType.Game && InView(cam);
            if (on)
            {
                var renderer = cam.GetUniversalAdditionalCameraData().scriptableRenderer;
                if (renderer == null) on = false;
                else
                {
                    m_Pass.Setup(m_Levels, m_Spread, m_RoomDistance, m_RoomBrightness, cam);
                    renderer.EnqueuePass(m_Pass);
                }
            }
            Shader.SetGlobalFloat(k_On, on ? 1f : 0f);
        }

        bool InView(Camera cam)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, m_Planes);
            foreach (var c in m_Cards)
            {
                if (c.Quad == null || !c.Quad.gameObject.activeInHierarchy) continue;
                var b = c.Renderer.bounds;
                b.Expand(0.2f);   // l'autre œil voit un peu plus loin que la caméra centrale
                if (GeometryUtility.TestPlanesAABB(m_Planes, b)) return true;
            }
            return false;
        }

        sealed class BlurPass : ScriptableRenderPass
        {
            static readonly int k_Offset = Shader.PropertyToID("_MRBlurOffset");
            static readonly int k_Result = Shader.PropertyToID("_MRPanelBlurTex");
            static readonly int k_RoomOn = Shader.PropertyToID("_MRRoomOn");
            static readonly int k_RoomTex = Shader.PropertyToID("_MRRoomTex");
            static readonly int k_RoomInvVP = Shader.PropertyToID("_MRRoomInvVP");
            static readonly int k_RoomWorldToCamera = Shader.PropertyToID("_MRRoomWorldToCamera");
            static readonly int k_RoomIntrinsics = Shader.PropertyToID("_MRRoomIntrinsics");
            static readonly int k_RoomParams = Shader.PropertyToID("_MRRoomParams");

            class PassData
            {
                public TextureHandle Source;
                public Material Material;
                public int Pass;
            }

            readonly Material m_Material;
            readonly Matrix4x4[] m_InvVP = new Matrix4x4[2];
            readonly TextureHandle[] m_Chain = new TextureHandle[6];
            int m_Levels;
            bool m_Room;

            public BlurPass(Material material)
            {
                m_Material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                requiresIntermediateTexture = true;   // l'image finale du casque ne peut pas être relue
            }

            public void Setup(int levels, float spread, float distance, float brightness, Camera cam)
            {
                m_Levels = levels;
                m_Material.SetFloat(k_Offset, spread);
                Texture image = null;
                var worldToCamera = Matrix4x4.identity;
                var intrinsics = Vector4.zero;
                var flip = false;
                m_Room = Room != null && Room.TryGet(cam, out image, out worldToCamera, out intrinsics, out flip) && image != null;
                m_Material.SetFloat(k_RoomOn, m_Room ? 1f : 0f);
                m_Material.SetTexture(k_RoomTex, m_Room ? image : Texture2D.blackTexture);
                m_Material.SetMatrix(k_RoomWorldToCamera, worldToCamera);
                m_Material.SetVector(k_RoomIntrinsics, intrinsics);
                m_Material.SetVector(k_RoomParams, new Vector4(distance, brightness, flip ? 1f : 0f, 0f));
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer || !resources.activeColorTexture.IsValid()) return;
                if (m_Room)
                {
                    var data = frame.Get<UniversalCameraData>();
                    for (var i = 0; i < 2; i++) m_InvVP[i] = (data.GetProjectionMatrix(i) * data.GetViewMatrix(i)).inverse;
                    m_Material.SetMatrixArray(k_RoomInvVP, m_InvVP);
                }

                var desc = graph.GetTextureDesc(resources.activeColorTexture);
                desc.msaaSamples = MSAASamples.None;
                desc.bindTextureMS = false;
                desc.depthBufferBits = DepthBits.None;
                desc.clearBuffer = false;
                desc.useMipMap = false;
                desc.filterMode = FilterMode.Bilinear;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.width = Mathf.Max(1, desc.width / 4);
                desc.height = Mathf.Max(1, desc.height / 4);
                for (var i = 0; i <= m_Levels; i++)
                {
                    desc.name = "_MRPanelBlur" + i;
                    m_Chain[i] = graph.CreateTexture(desc);
                    desc.width = Mathf.Max(1, desc.width / 2);
                    desc.height = Mathf.Max(1, desc.height / 2);
                }
                Blit(graph, resources.activeColorTexture, m_Chain[0], 0, false);
                for (var i = 0; i < m_Levels; i++) Blit(graph, m_Chain[i], m_Chain[i + 1], 1, false);
                for (var i = m_Levels; i > 0; i--) Blit(graph, m_Chain[i], m_Chain[i - 1], 2, i == 1);
            }

            void Blit(RenderGraph graph, TextureHandle source, TextureHandle target, int pass, bool last)
            {
                using var builder = graph.AddRasterRenderPass<PassData>("MR Panel Blur", out var data);
                data.Source = source;
                data.Material = m_Material;
                data.Pass = pass;
                builder.UseTexture(source);
                builder.SetRenderAttachment(target, 0);
                if (last)
                {
                    builder.AllowPassCulling(false);
                    builder.SetGlobalTextureAfterPass(target, k_Result);
                }
                builder.SetRenderFunc(static (PassData d, RasterGraphContext c) =>
                    Blitter.BlitTexture(c.cmd, d.Source, new Vector4(1f, 1f, 0f, 0f), d.Material, d.Pass));
            }
        }
    }
}
