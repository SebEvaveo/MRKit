using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Poi
{
    /// <summary>
    /// The dotted path of a guided tour: dashes on the ground from each point to the next, drawn only between two
    /// points that are both shown (a <see cref="PoiSequence"/> shows three at a time). Each dash is an instance of an
    /// authored prefab (<c>PF_PoiPathDash</c>: one metre long along Z, lying flat, stretched here to the dash's length
    /// and width), placed under this object, so the path moves and scales with the board it is on.
    /// Rebuilt only when <see cref="Show"/> is called.
    /// </summary>
    public sealed class PoiPath : MonoBehaviour, Evaveo.MRKit.Core.Modules.IThemeTint
    {
        [Tooltip("One dash: a prefab one metre long along Z, lying flat (Kit Poi/Prefabs/PF_PoiPathDash).")]
        [SerializeField]
        GameObject m_Dash;

        [Tooltip("Distance between the starts of two dashes, in this object's units (the board's metres).")]
        [SerializeField, Min(0.001f)]
        float m_Spacing = 0.016f;

        [Tooltip("Length of a dash, in this object's units.")]
        [SerializeField, Min(0.0005f)]
        float m_DashLength = 0.008f;

        [Tooltip("Width of a dash, in this object's units.")]
        [SerializeField, Min(0.0005f)]
        float m_DashWidth = 0.002f;

        [Tooltip("No dash this close to a point (its base and halo), in this object's units.")]
        [SerializeField, Min(0f)]
        float m_EndGap = 0.02f;

        [Tooltip("Height of the dashes above the line between the points' bases, in this object's units.")]
        [SerializeField]
        float m_Lift = 0.001f;

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int k_ClipOn = Shader.PropertyToID("_GMBoardClipOn");
        static readonly int k_Clip = Shader.PropertyToID("_GMBoardClip");

        readonly List<GameObject> m_Pool = new();
        readonly List<PoiPathLayout.Dash> m_Layout = new();
        MaterialPropertyBlock m_Block;
        bool m_HasColor;
        Color m_Color;
        int m_Used;

        /// <summary>
        /// Dashes between point i and i + 1 when both are visible. <paramref name="points"/> are the points' bases
        /// (on the ground), in the tour's order; a null point breaks the path there. <paramref name="clear"/> (optional)
        /// says which points keep the end gap around them: a point of interest does, a bend of a route (a plain
        /// marker the path only goes through) does not, so the dashes run on through the bend. Null: every point.
        /// </summary>
        public void Show(IList<Transform> points, IList<bool> visible, IList<bool> clear = null)
        {
            m_Used = 0;
            if (m_Dash != null && points != null && visible != null)
            {
                for (var i = 0; i + 1 < points.Count && i + 1 < visible.Count; i++)
                {
                    if (!visible[i] || !visible[i + 1] || points[i] == null || points[i + 1] == null)
                        continue;
                    var a = transform.InverseTransformPoint(points[i].position);
                    var b = transform.InverseTransformPoint(points[i + 1].position);
                    var gapA = clear == null || i >= clear.Count || clear[i] ? m_EndGap : 0f;
                    var gapB = clear == null || i + 1 >= clear.Count || clear[i + 1] ? m_EndGap : 0f;
                    PoiPathLayout.Dashes(a, b, m_Spacing, m_DashLength, gapA, gapB, m_Layout);
                    foreach (var dash in m_Layout)
                        Place(dash);
                }
            }
            for (var i = m_Used; i < m_Pool.Count; i++)
            {
                if (m_Pool[i] != null && m_Pool[i].activeSelf)
                    m_Pool[i].SetActive(false);
            }
        }

        // Zone zoomée (découpe de la maquette publiée en globals) : un tiret hors de la fenêtre ne se dessine pas, sinon
        // le trajet continue dans le vide au-delà du bord découpé.
        void LateUpdate()
        {
            var on = Shader.GetGlobalFloat(k_ClipOn) > 0.5f;
            var clip = on ? Shader.GetGlobalMatrix(k_Clip) : Matrix4x4.identity;
            for (var i = 0; i < m_Used && i < m_Pool.Count; i++)
            {
                var dash = m_Pool[i];
                if (dash == null) continue;
                var inside = true;
                if (on)
                {
                    var p = clip.MultiplyPoint3x4(dash.transform.position);
                    inside = Mathf.Abs(p.x) <= 1f && Mathf.Abs(p.z) <= 1f && p.y >= -1f;
                }
                foreach (var r in dash.GetComponentsInChildren<Renderer>(true))
                    if (r.enabled != inside) r.enabled = inside;
            }
        }

        /// <summary>No dash at all.</summary>
        public void Hide() => Show(null, null);

        /// <summary>Tints the dashes like the points (<see cref="PoiPoint.Tint"/> of the authored colour).</summary>
        public void SetColor(Color color)
        {
            m_HasColor = true;
            m_Color = color;
            foreach (var dash in m_Pool)
                Tint(dash);
        }

        void Place(PoiPathLayout.Dash dash)
        {
            GameObject instance;
            if (m_Used < m_Pool.Count && m_Pool[m_Used] != null)
                instance = m_Pool[m_Used];
            else
            {
                instance = Instantiate(m_Dash, transform);
                instance.name = "Dash";
                Tint(instance);
                if (m_Used < m_Pool.Count)
                    m_Pool[m_Used] = instance;
                else
                    m_Pool.Add(instance);
            }
            m_Used++;
            var t = instance.transform;
            t.localPosition = dash.Center + Vector3.up * m_Lift;
            t.localRotation = Quaternion.LookRotation(dash.Direction, Vector3.up);
            t.localScale = new Vector3(m_DashWidth, 1f, m_DashLength);
            if (!instance.activeSelf)
                instance.SetActive(true);
        }

        void Tint(GameObject dash)
        {
            if (!m_HasColor || dash == null)
                return;
            m_Block ??= new MaterialPropertyBlock();
            foreach (var r in dash.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial == null || !r.sharedMaterial.HasProperty(k_BaseColor))
                    continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetColor(k_BaseColor, PoiPoint.Tint(r.sharedMaterial.GetColor(k_BaseColor), m_Color));
                r.SetPropertyBlock(m_Block);
            }
        }
    }

    /// <summary>Where the dashes of one segment go. Pure logic.</summary>
    public static class PoiPathLayout
    {
        public struct Dash
        {
            public Vector3 Center;
            /// <summary>Unit direction from the segment's start to its end, horizontal.</summary>
            public Vector3 Direction;
        }

        /// <summary>
        /// Dashes from <paramref name="a"/> to <paramref name="b"/> (cleared first): <paramref name="dashLength"/> long,
        /// one every <paramref name="spacing"/>, none within <paramref name="endGap"/> of either end, the leftover space
        /// split evenly between both ends. Too short a segment gets none.
        /// </summary>
        public static void Dashes(Vector3 a, Vector3 b, float spacing, float dashLength, float endGap, List<Dash> into) =>
            Dashes(a, b, spacing, dashLength, endGap, endGap, into);

        /// <summary>Same, with a different gap at each end (<paramref name="gapA"/> at <paramref name="a"/>).</summary>
        public static void Dashes(Vector3 a, Vector3 b, float spacing, float dashLength, float gapA, float gapB, List<Dash> into)
        {
            into.Clear();
            var flat = b - a;
            flat.y = 0f;
            var length = flat.magnitude;
            if (length < 1e-5f || spacing <= 0f || dashLength <= 0f)
                return;
            var usable = length - gapA - gapB;
            if (usable < dashLength)
                return;
            var count = 1 + Mathf.FloorToInt((usable - dashLength) / spacing);
            var span = (count - 1) * spacing + dashLength;
            var start = gapA + (usable - span) * 0.5f + dashLength * 0.5f;
            var direction = flat / length;
            for (var i = 0; i < count; i++)
            {
                var t = (start + i * spacing) / length;
                into.Add(new Dash { Center = Vector3.Lerp(a, b, t), Direction = direction });
            }
        }
    }
}
