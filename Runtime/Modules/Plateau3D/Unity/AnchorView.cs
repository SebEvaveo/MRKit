using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Un ancrage de la maquette (objet <c>Anchor_&lt;Id&gt;</c>, Kit Plateau3D) : montre l'état demandé à partir des pièces du
    /// prefab posé dessous, reconnues à leur suffixe (<c>_Fondations</c>, <c>_Murs</c>, <c>_Toit</c>, <c>_Decor</c>, <c>_Extra</c>).
    /// Les objets sans suffixe sont visibles dès que l'ancrage n'est pas absent. Ajouté par <see cref="CarteBoard"/> au besoin.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AnchorView : MonoBehaviour
    {
        sealed class PieceGroup
        {
            public Transform T;
            public Piece Piece;
            public Vector3 Scale;
            public Vector3 Position;
            /// <summary>Bas des meshes de la pièce dans son propre repère (murs en chantier : écrasés depuis là).</summary>
            public float BaseY;
            public Renderer[] Renderers;
        }

        const string k_ScaffoldName = "Echafaudages";

        readonly List<PieceGroup> m_Groups = new();
        readonly List<Renderer> m_Loose = new();
        bool m_Collected;
        GameObject m_Scaffold;
        static MaterialPropertyBlock s_Block;
        static readonly int s_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int s_Color = Shader.PropertyToID("_Color");

        Bounds m_Bounds;
        bool m_HasBounds;

        public string AnchorId { get; set; }
        /// <summary>Emprise de l'ancrage dans son propre repère (tous les meshes, actifs ou non), relevée par <see cref="Collect"/>.</summary>
        public Bounds LocalBounds => m_Bounds;
        public AnchorState State { get; private set; } = AnchorState.Actif;
        /// <summary>Échafaudages posés par cette vue (null tant qu'aucun chantier n'a été montré).</summary>
        public GameObject Scaffold => m_Scaffold;

        /// <summary>Relit les pièces (à rappeler si le prefab sous l'ancrage a été remplacé).</summary>
        public void Collect()
        {
            // Un échafaudage déjà sous l'ancrage (aperçu enregistré dans une scène ou un prefab, ou référence perdue au
            // rechargement des scripts dans l'Editor) est repris : sinon il resterait affiché à toutes les époques, à
            // côté de celui qu'on créerait (GalloRomaine, 2026-12-17).
            if (m_Scaffold == null)
            {
                var existing = transform.Find(k_ScaffoldName);
                if (existing != null) m_Scaffold = existing.gameObject;
            }
            m_Groups.Clear();
            m_Loose.Clear();
            var stack = new List<Transform> { transform };
            for (var i = 0; i < stack.Count; i++)
            {
                var t = stack[i];
                if (m_Scaffold != null && t == m_Scaffold.transform) continue;
                var p = t == transform ? Piece.None : AnchorStates.PieceOf(t.name);
                if (p != Piece.None)
                {
                    m_Groups.Add(new PieceGroup { T = t, Piece = p, Scale = t.localScale, Position = t.localPosition, BaseY = BaseOf(t),
                                                  Renderers = t.GetComponentsInChildren<Renderer>(true) });
                    continue; // tout ce qui est dessous appartient à cette pièce
                }
                var r = t.GetComponent<Renderer>();
                if (r != null && t != transform) m_Loose.Add(r);
                foreach (Transform c in t) stack.Add(c);
            }
            m_HasBounds = false;
            var toLocal = transform.worldToLocalMatrix;
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || (m_Scaffold != null && mf.transform.IsChildOf(m_Scaffold.transform))) continue;
                var b = mf.sharedMesh.bounds;
                var m = toLocal * mf.transform.localToWorldMatrix;
                for (var k = 0; k < 8; k++)
                {
                    var c = m.MultiplyPoint3x4(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z));
                    if (!m_HasBounds) { m_Bounds = new Bounds(c, Vector3.zero); m_HasBounds = true; }
                    else m_Bounds.Encapsulate(c);
                }
            }
            m_Collected = true;
        }

        /// <summary>Plus bas point des meshes sous <paramref name="t"/>, dans le repère local de <paramref name="t"/>.</summary>
        static float BaseOf(Transform t)
        {
            var min = float.PositiveInfinity;
            var toLocal = t.worldToLocalMatrix;
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                var m = toLocal * mf.transform.localToWorldMatrix;
                for (var k = 0; k < 8; k++)
                    min = Mathf.Min(min, m.MultiplyPoint3x4(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y,
                                                                       (k & 4) == 0 ? b.min.z : b.max.z)).y);
            }
            return float.IsInfinity(min) ? 0f : min;
        }

        public void Apply(AnchorState state, StateLook look, Color dirtyTint, Color ruinTint, GameObject scaffoldPrefab)
        {
            if (!m_Collected) Collect();
            State = state;
            var present = state != AnchorState.Absent;
            foreach (var g in m_Groups)
            {
                if (g.T == null) continue;
                var on = look.Shows(g.Piece);
                g.T.gameObject.SetActive(on);
                var walls = g.Piece == Piece.Murs;
                g.T.localScale = walls ? new Vector3(g.Scale.x, g.Scale.y * look.WallHeight, g.Scale.z) : g.Scale;
                g.T.localPosition = walls
                    ? g.Position + g.T.localRotation * new Vector3(0f, AnchorStates.WallBaseOffset(g.BaseY, g.Scale.y, look.WallHeight), 0f)
                    : g.Position;
                if (on) Tint(g.Renderers, look.Wear, dirtyTint, ruinTint);
            }
            foreach (var r in m_Loose)
                if (r != null)
                {
                    r.enabled = present;
                    if (present) Tint(new[] { r }, look.Wear, dirtyTint, ruinTint);
                }
            SetScaffold(look.Scaffold && present ? scaffoldPrefab : null, look.WallHeight);
        }

        /// <summary>
        /// Pose le kit d'échafaudages autour de l'emprise. Convention du prefab : authoré autour d'un cube de 1 m, pivot au
        /// centre de la base ; il est étiré à l'emprise (+10 %) et à la hauteur des murs en chantier.
        /// </summary>
        void SetScaffold(GameObject prefab, float wallHeight)
        {
            if (prefab == null)
            {
                if (m_Scaffold != null) m_Scaffold.SetActive(false);
                return;
            }
            if (m_Scaffold == null)
            {
                m_Scaffold = Instantiate(prefab, transform, false);
                m_Scaffold.name = k_ScaffoldName;
            }
            if (m_HasBounds)
            {
                var b = m_Bounds;
                var h = Mathf.Max(0.5f, (b.max.y - Mathf.Max(b.min.y, 0f)) * wallHeight);
                m_Scaffold.transform.localPosition = new Vector3(b.center.x, Mathf.Max(b.min.y, 0f), b.center.z);
                m_Scaffold.transform.localRotation = Quaternion.identity;
                m_Scaffold.transform.localScale = new Vector3(b.size.x * 1.1f, h, b.size.z * 1.1f);
            }
            m_Scaffold.SetActive(true);
        }

        static void Tint(IEnumerable<Renderer> renderers, Wear wear, Color dirty, Color ruin)
        {
            s_Block ??= new MaterialPropertyBlock();
            foreach (var r in renderers)
            {
                if (r == null) continue;
                if (wear == Wear.None)
                {
                    r.SetPropertyBlock(null);
                    continue;
                }
                var m = r.sharedMaterial;
                if (m == null) continue;
                var id = m.HasProperty(s_BaseColor) ? s_BaseColor : m.HasProperty(s_Color) ? s_Color : -1;
                if (id < 0) continue;
                var tint = wear == Wear.Dirty ? dirty : ruin;
                r.GetPropertyBlock(s_Block);
                s_Block.SetColor(id, m.GetColor(id) * tint);
                r.SetPropertyBlock(s_Block);
            }
        }
    }
}
