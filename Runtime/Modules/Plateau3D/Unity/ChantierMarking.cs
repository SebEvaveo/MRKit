using System.Collections.Generic;
using Evaveo.MRKit.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Montre qu'un bâtiment est en construction (état « chantier » du Kit Plateau3D), à la place des échafaudages :
    /// <list type="bullet">
    /// <item>le bâtiment passe en <b>esquisse</b> : son lavis est presque retiré (bloc de propriétés sur ses renderers,
    /// matériaux inchangés), l'encre reste ;</item>
    /// <item>l'emprise est <b>balisée par des piquets à fanion reliés par un cordeau</b>, à taille fixe sur la table
    /// (exagérée pour être lisible).</item>
    /// </list>
    /// À poser sur la racine du prefab de chantier (<c>PF_Chantier_01</c>, champ « Scaffold » de <c>CarteBoard</c>). Le Kit
    /// instancie ce prefab sous l'ancrage et l'étire à l'emprise ×1,1 et à la hauteur des murs : on n'en garde que la
    /// position et l'emprise, piquets et cordeau sont dessinés (pas d'objets créés) à l'échelle du plateau.
    /// Deux chantiers dont les balisages se touchent (forum et temple) n'en font qu'un : un seul rectangle autour des
    /// deux, dessiné par l'un d'eux (le plus petit identifiant).
    /// L'esquisse est un <see cref="MaterialPropertyBlock"/> que le Kit remplace de
    /// lui-même quand l'état change (teinte d'usure ou bloc vide) ; on ne retire à la désactivation que le nôtre.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("MRKit/Plateau 3D/Chantier - piquets et esquisse")]
    public sealed class ChantierMarking : MonoBehaviour
    {
        static readonly int s_Marker = Shader.PropertyToID("_GRChantierSketch");
        static readonly int s_PigmentDensity = Shader.PropertyToID("_PigmentDensity");
        static readonly int s_StainThreshold = Shader.PropertyToID("_StainThreshold");

        [Header("Balisage (unités du plateau = mètres de table au zoom de référence)")]
        [SerializeField] GameObject m_Stake;
        [SerializeField] GameObject m_Cord;
        [Tooltip("Écart maximal entre deux piquets.")]
        [SerializeField] float m_Spacing = 0.06f;
        [Tooltip("Grossissement des piquets et du cordeau par rapport aux modèles (piquet de 1,6 cm, cordeau de 0,7 mm).")]
        [SerializeField] float m_Size = 1.8f;
        [Tooltip("Longueur du tronçon de cordeau tel que modélisé (le long de +x), étiré à la distance entre piquets.")]
        [SerializeField] float m_CordLength = 0.02f;
        [Tooltip("Hauteur du cordeau, à la taille des modèles (multipliée par le grossissement).")]
        [SerializeField] float m_CordHeight = 0.0115f;
        [Tooltip("Recul du balisage autour de l'emprise, pour laisser respirer le bâtiment.")]
        [SerializeField] float m_Margin = 0.015f;
        [Tooltip("Part de l'objet de chantier occupée par l'emprise (le Kit l'élargit de ×1,1).")]
        [SerializeField] float m_Footprint = 1f / 1.1f;
        [Tooltip("Échelle uniforme du plateau à laquelle ces tailles sont données (cf. AquarelleBoardSpace).")]
        [SerializeField] float m_ReferenceScale = 1f;

        [Header("Esquisse du bâtiment")]
        [SerializeField] bool m_Sketch = true;
        [Range(0.1f, 1.5f)] [SerializeField] float m_PigmentDensity = 0.12f;
        [Tooltip("Seuil d'apparition des taches ; au-delà de 0,6 (borne du matériau), seules les plus chargées restent.")]
        [Range(0.02f, 1f)] [SerializeField] float m_StainThreshold = 0.95f;

        struct Part { public Mesh Mesh; public int Sub; public Material Mat; public Matrix4x4 Local; }

        readonly List<(Part part, Matrix4x4 world)> m_Draws = new();
        readonly List<Renderer> m_Building = new();
        MaterialPropertyBlock m_Block;
        Matrix4x4 m_Last;
        float m_LastBoard;
        int m_Seen = -1;
        bool m_Resketch;

        IBoardProbeSampler m_Sampler;
        MaterialPropertyBlock m_ProbeBlock;
        int m_ProbeFrame = -1;
        bool m_ProbeLit;
        static readonly SphericalHarmonicsL2[] s_Sh = new SphericalHarmonicsL2[1];
        static readonly Vector4[] s_Occlusion = { Vector4.one };

        static readonly List<ChantierMarking> s_All = new();
        static int s_Version;

        void OnEnable()
        {
            m_Last = default;
            if (!s_All.Contains(this)) s_All.Add(this);
            s_Version++;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            s_All.Remove(this);
            s_Version++;
            ClearSketch();
        }

        /// <summary>Réglage changé dans l'inspecteur (ou sur le prefab) : balisage et esquisse refaits tout de suite.</summary>
        void OnValidate()
        {
            s_Version++;            // tous les chantiers redessinent (un groupe dépend des réglages de chacun)
            m_Resketch = true;      // notre bloc est déjà posé : le reposer (ou le retirer) au prochain rendu
#if UNITY_EDITOR
            // le prefab lui-même (PF_Chantier_01) : le Kit en pose des copies sans lien (Instantiate) ; on leur recopie
            // les réglages pour voir la modification sur les chantiers affichés
            if (UnityEditor.EditorUtility.IsPersistent(this))
                UnityEditor.EditorApplication.delayCall += PushToCopies;
            UnityEditor.SceneView.RepaintAll();
#endif
        }

#if UNITY_EDITOR
        void PushToCopies()
        {
            if (this == null) return;
            foreach (var other in s_All.ToArray())
            {
                if (other == null || other == this || UnityEditor.EditorUtility.IsPersistent(other)) continue;
                if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(other)) continue;   // lié : Unity le met à jour
                if (other.m_Stake != m_Stake) continue;                                    // copie d'un autre prefab
                var building = new List<Renderer>(other.m_Building);
                UnityEditor.EditorUtility.CopySerialized(this, other);
                other.m_Building.Clear(); other.m_Building.AddRange(building);
                other.OnValidate();
            }
            UnityEditor.SceneView.RepaintAll();
        }
#endif

        void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (this == null || !isActiveAndEnabled) return;
            Refresh();
            if (m_Sketch) ApplySketch();
            else if (m_Resketch) ClearSketch();
            m_Resketch = false;
            if (m_Draws.Count == 0) return;
            var lit = SampleProbes();
            foreach (var (part, world) in m_Draws)
            {
                var rp = new RenderParams(part.Mat)
                {
                    camera = cam,
                    layer = gameObject.layer,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                };
                if (lit)
                {
                    // dessiné sans renderer : BoardLightProbes ne peut pas le suivre, on lui demande la lumière ici
                    rp.lightProbeUsage = LightProbeUsage.CustomProvided;
                    rp.matProps = m_ProbeBlock;
                }
                else rp.lightProbeUsage = LightProbeUsage.BlendProbes;
                Graphics.RenderMesh(rp, part.Mesh, part.Sub, world);
            }
        }

        /// <summary>
        /// Lumière des probes du plateau au centre du balisage (<see cref="IBoardProbeSampler"/>), une fois par image :
        /// elle suit le plateau posé et tourné sur la table, et l'époque montrée. Faux sans probes de plateau.
        /// </summary>
        bool SampleProbes()
        {
            if (m_ProbeFrame == Time.frameCount) return m_ProbeLit;
            m_ProbeFrame = Time.frameCount;
            m_ProbeLit = false;
            if (m_Sampler == null || (m_Sampler is Object o && o == null))
                m_Sampler = GetComponentInParent<IBoardProbeSampler>(true);
            if (m_Sampler == null || !m_Sampler.TrySample(transform.position, out var sh)) return false;
            m_ProbeBlock ??= new MaterialPropertyBlock();
            s_Sh[0] = sh;
            m_ProbeBlock.Clear();
            m_ProbeBlock.CopySHCoefficientArraysFrom(s_Sh);
            m_ProbeBlock.CopyProbeOcclusionArrayFrom(s_Occlusion);
            m_ProbeLit = true;
            return true;
        }

        Transform Board()
        {
            var board = GetComponentInParent<CarteBoard>();
            return board != null ? board.transform : null;
        }

        float BoardScale()
        {
            var board = Board();
            var s = board != null ? board.lossyScale.x : 1f;
            return s / Mathf.Max(1e-6f, m_ReferenceScale);
        }

        /// <summary>Rectangle du balisage (emprise + recul) dans le repère du plateau, et hauteur du sol.</summary>
        bool TryRect(Transform board, out Rect rect, out float y)
        {
            rect = default; y = 0f;
            if (board == null) return false;
            var h = 0.5f * m_Footprint;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            for (var k = 0; k < 4; k++)
            {
                var p = board.InverseTransformPoint(transform.TransformPoint(new Vector3((k & 1) == 0 ? -h : h, 0f, (k & 2) == 0 ? -h : h)));
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
                y += p.y / 4f;
            }
            var mg = m_Margin / Mathf.Max(1e-6f, m_ReferenceScale);
            rect = Rect.MinMaxRect(x0 - mg, z0 - mg, x1 + mg, z1 + mg);
            return true;
        }

        /// <summary>
        /// Recalcule le balisage quand le Kit a déplacé ou étiré un chantier (celui-ci ou un voisin), ou que le plateau a
        /// changé d'échelle. Les chantiers dont les rectangles se touchent sont regroupés ; le meneur du groupe dessine
        /// le rectangle qui les englobe, les autres ne dessinent rien (leur bâtiment reste en esquisse).
        /// </summary>
        void Refresh()
        {
            var b = BoardScale();
            var m = transform.localToWorldMatrix;
            if (m != m_Last || !Mathf.Approximately(b, m_LastBoard))
            {
                m_Last = m; m_LastBoard = b;
                s_Version++;
                CollectBuilding();
            }
            if (m_Seen == s_Version) return;
            m_Seen = s_Version;
            m_Draws.Clear();
            var board = Board();
            if (m_Stake == null || m_Cord == null || !TryRect(board, out var rect, out var y)) return;

            // groupe : chantiers actifs du même plateau dont les rectangles se touchent, de proche en proche
            var group = new List<(ChantierMarking who, Rect r)> { (this, rect) };
            for (var g = 0; g < group.Count; g++)
                foreach (var other in s_All)
                {
                    if (other == null || !other.isActiveAndEnabled || group.Exists(e => e.who == other)) continue;
                    if (other.Board() != board || !other.TryRect(board, out var r2, out _)) continue;
                    if (r2.Overlaps(group[g].r)) group.Add((other, r2));
                }
            foreach (var e in group)
                if (e.who.GetInstanceID() < GetInstanceID()) return;   // un autre mène le groupe
            foreach (var e in group)
                rect = Rect.MinMaxRect(Mathf.Min(rect.xMin, e.r.xMin), Mathf.Min(rect.yMin, e.r.yMin),
                                       Mathf.Max(rect.xMax, e.r.xMax), Mathf.Max(rect.yMax, e.r.yMax));

            var stakeParts = PartsOf(m_Stake);
            var cordParts = PartsOf(m_Cord);
            var up = board.up;
            var corners = new[]
            {
                board.TransformPoint(new Vector3(rect.xMin, y, rect.yMin)), board.TransformPoint(new Vector3(rect.xMax, y, rect.yMin)),
                board.TransformPoint(new Vector3(rect.xMax, y, rect.yMax)), board.TransformPoint(new Vector3(rect.xMin, y, rect.yMax)),
            };
            var spacing = Mathf.Max(1e-4f, m_Spacing * b);
            for (var e = 0; e < 4; e++)
            {
                var a = corners[e];
                var c = corners[(e + 1) % 4];
                var len = Vector3.Distance(a, c);
                var n = Mathf.Max(1, Mathf.CeilToInt(len / spacing));
                var dir = (c - a) / Mathf.Max(1e-6f, len);
                // fanions tournés vers l'extérieur du côté courant
                var outward = Vector3.Cross(up, dir);
                var stakeRot = Quaternion.LookRotation(Vector3.Cross(outward, up), up);
                for (var i = 0; i < n; i++)
                {
                    var p = Vector3.Lerp(a, c, (float)i / n);
                    var w = Matrix4x4.TRS(p, stakeRot, Vector3.one * (b * m_Size));
                    foreach (var part in stakeParts) m_Draws.Add((part, w * part.Local));
                }
                var cordRot = Quaternion.LookRotation(dir, up) * Quaternion.Euler(0f, -90f, 0f);   // +x du troncon -> dir
                var cw = Matrix4x4.TRS(a + up * (m_CordHeight * b * m_Size), cordRot, new Vector3(len / Mathf.Max(1e-6f, m_CordLength * b) * b, b * m_Size, b * m_Size));
                foreach (var part in cordParts) m_Draws.Add((part, cw * part.Local));
            }
        }

        static List<Part> PartsOf(GameObject prefab)
        {
            var parts = new List<Part>();
            var root = prefab.transform.worldToLocalMatrix;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || r == null) continue;
                var mats = r.sharedMaterials;
                for (var s = 0; s < mf.sharedMesh.subMeshCount && s < mats.Length; s++)
                    if (mats[s] != null)
                        parts.Add(new Part { Mesh = mf.sharedMesh, Sub = s, Mat = mats[s], Local = root * mf.transform.localToWorldMatrix });
            }
            return parts;
        }

        void CollectBuilding()
        {
            m_Building.Clear();
            var anchor = transform.parent;
            if (anchor == null) return;
            foreach (var r in anchor.GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(transform)) m_Building.Add(r);
        }

        void ApplySketch()
        {
            m_Block ??= new MaterialPropertyBlock();
            foreach (var r in m_Building)
            {
                if (r == null) continue;
                // un bloc déjà posé n'est remplacé que s'il est le nôtre et que les réglages ont changé ; le Kit vide le
                // bloc quand l'état change, un autre bloc (teinte d'usure…) n'est jamais écrasé
                if (r.HasPropertyBlock() && !(m_Resketch && IsOurs(r))) continue;
                m_Block.Clear();
                m_Block.SetFloat(s_Marker, 1f);
                m_Block.SetFloat(s_PigmentDensity, m_PigmentDensity);
                m_Block.SetFloat(s_StainThreshold, m_StainThreshold);
                r.SetPropertyBlock(m_Block);
            }
        }

        static MaterialPropertyBlock s_Probe;

        static bool IsOurs(Renderer r)
        {
            s_Probe ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(s_Probe);
            return s_Probe.HasFloat(s_Marker);
        }

        void ClearSketch()
        {
            foreach (var r in m_Building)
                if (r != null && r.HasPropertyBlock() && IsOurs(r)) r.SetPropertyBlock(null);
        }
    }
}
