using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Masque d'une zone de maquette vu de dessus (Kit, 2026-12-04) : la forme de la zone (un renderer de la maquette,
    /// ex. son sol coloré) et ses extensions (boîtes), plus une marge, dessinées dans une texture R8 dans le repère de la
    /// maquette. Publié en globales tant qu'il est actif : <c>_GMZoneMaskOn</c>, <c>_GMZoneMask</c>,
    /// <c>_GMZoneWorldToMask</c> (monde → uv du masque). Côté shader, après la découpe de la fenêtre :
    /// <c>if (_GMZoneMaskOn &gt; 0.5) { float2 uv = mul(_GMZoneWorldToMask, float4(positionWS, 1)).xy;
    /// clip(SAMPLE_TEXTURE2D(_GMZoneMask, sampler_GMZoneMask, uv).r - 0.5); }</c> (hors du masque : 0, coupé).
    /// <c>_GMZoneWorldToMask</c> donne aussi en z la hauteur dans le repère de la maquette : les murs (matériau à
    /// <c>_WallCut</c> = 1) y sont coupés au-dessus de <c>_GMZoneWallTop</c> (0 = pas de coupe), comme une maquette
    /// d'architecte ouverte. Un masque est dessiné une fois par forme et gardé.
    /// </summary>
    public sealed class BoardZoneMask
    {
        static readonly int k_On = Shader.PropertyToID("_GMZoneMaskOn");
        static readonly int k_Mask = Shader.PropertyToID("_GMZoneMask");
        static readonly int k_WorldToMask = Shader.PropertyToID("_GMZoneWorldToMask");
        static readonly int k_Matrix = Shader.PropertyToID("_GMZoneMaskMatrix");
        static readonly int k_Value = Shader.PropertyToID("_GMZoneMaskValue");
        static readonly int k_WallTop = Shader.PropertyToID("_GMZoneWallTop");

        sealed class Entry
        {
            public RenderTexture Texture;
            public Rect Rect;
        }

        readonly Dictionary<Renderer, Entry> m_Kept = new();
        Material m_Material;
        Entry m_Current;
        Transform m_Space;

        /// <summary>Vrai quand un masque est publié.</summary>
        public bool Active => m_Current != null;

        /// <summary>
        /// Dessine (ou reprend) le masque de <paramref name="shape"/> dans le repère <paramref name="space"/> (la racine
        /// de la maquette, celle qui grossit) et le publie. Faux si rien n'est possible (pas de forme, pas de shader) :
        /// la découpe reste celle de la fenêtre.
        /// </summary>
        public bool Use(Transform space, Renderer shape, IReadOnlyList<BoxCollider> extensions, float margin, int size,
            float wallTop = 0f)
        {
            Shader.SetGlobalFloat(k_WallTop, wallTop);
            Clear();
            if (space == null || shape == null || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8))
                return false;
            if (m_Material == null)
            {
                var shader = Resources.Load<Shader>("MRKitZoneMask");
                if (shader == null) return false;
                m_Material = new Material(shader) { name = "MRKit zone mask", hideFlags = HideFlags.HideAndDontSave };
            }
            if (!m_Kept.TryGetValue(shape, out var entry) || entry.Texture == null)
                m_Kept[shape] = entry = Draw(space, shape, extensions, Mathf.Max(0f, margin), Mathf.Clamp(size, 32, 2048));
            m_Current = entry;
            m_Space = space;
            Shader.SetGlobalTexture(k_Mask, entry.Texture);
            Shader.SetGlobalFloat(k_On, 1f);
            Refresh();
            return true;
        }

        /// <summary>Remet le passage monde → masque à jour (la maquette bouge pendant le zoom) : chaque image.</summary>
        public void Refresh()
        {
            if (m_Current == null || m_Space == null) return;
            var r = m_Current.Rect;
            var uv = Matrix4x4.zero;
            uv.m00 = 1f / r.width;
            uv.m03 = -r.xMin / r.width;
            uv.m12 = 1f / r.height;
            uv.m13 = -r.yMin / r.height;
            uv.m21 = 1f;   // z = hauteur dans le repère de la maquette (coupe des murs, _GMZoneWallTop)
            uv.m33 = 1f;
            Shader.SetGlobalMatrix(k_WorldToMask, uv * m_Space.worldToLocalMatrix);
        }

        /// <summary>Plus de masque publié (les masques dessinés restent gardés).</summary>
        public void Clear()
        {
            m_Current = null;
            Shader.SetGlobalFloat(k_On, 0f);
        }

        /// <summary>Libère les textures.</summary>
        public void Dispose()
        {
            Clear();
            foreach (var e in m_Kept.Values)
                if (e.Texture != null) Object.Destroy(e.Texture);
            m_Kept.Clear();
            if (m_Material != null) Object.Destroy(m_Material);
        }

        static Vector3 Corner(int i) => new(i % 2 == 0 ? -0.5f : 0.5f, i / 2 % 2 == 0 ? -0.5f : 0.5f, i < 4 ? -0.5f : 0.5f);

        static Matrix4x4 BoxMatrix(BoxCollider box) =>
            box.transform.localToWorldMatrix * Matrix4x4.TRS(box.center, Quaternion.identity, box.size);

        Entry Draw(Transform space, Renderer shape, IReadOnlyList<BoxCollider> extensions, float margin, int size)
        {
            var lo = new Vector2(float.MaxValue, float.MaxValue);
            var hi = new Vector2(float.MinValue, float.MinValue);
            void Grow(Vector3 world)
            {
                var p = space.InverseTransformPoint(world);
                lo = Vector2.Min(lo, new Vector2(p.x, p.z));
                hi = Vector2.Max(hi, new Vector2(p.x, p.z));
            }
            var lb = shape.localBounds;
            for (var i = 0; i < 8; i++)
                Grow(shape.localToWorldMatrix.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.size, Corner(i))));
            var boxes = new List<Matrix4x4>();
            if (extensions != null)
                foreach (var box in extensions)
                    if (box != null)
                    {
                        var m = BoxMatrix(box);
                        boxes.Add(m);
                        for (var i = 0; i < 8; i++) Grow(m.MultiplyPoint3x4(Corner(i)));
                    }
            var span = hi - lo + Vector2.one * (2f * margin);
            var grow = margin + Mathf.Max(span.x, span.y) * 2f / size;
            lo -= Vector2.one * grow;
            hi += Vector2.one * grow;
            var rect = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            var w = rect.width >= rect.height ? size : Mathf.Max(16, Mathf.CeilToInt(size * rect.width / rect.height));
            var h = rect.height > rect.width ? size : Mathf.Max(16, Mathf.CeilToInt(size * rect.height / rect.width));
            var texture = new RenderTexture(w, h, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
            {
                name = "MRKit zone mask " + shape.name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
            };
            texture.Create();

            // Repère de la maquette → espace de clip du masque : x et z sur le rectangle en -1..1.
            var toClip = Matrix4x4.zero;
            toClip.m00 = 2f / rect.width;
            toClip.m03 = -2f * rect.xMin / rect.width - 1f;
            toClip.m12 = 2f / rect.height;
            toClip.m13 = -2f * rect.yMin / rect.height - 1f;
            toClip.m23 = 0.5f;
            toClip.m33 = 1f;
            var fromWorld = space.worldToLocalMatrix;
            var cube = boxes.Count > 0 ? Resources.GetBuiltinResource<Mesh>("Cube.fbx") : null;
            var submeshes = Mathf.Max(1, shape.sharedMaterials.Length);

            using var cmd = new CommandBuffer { name = "MRKit zone mask" };
            cmd.SetRenderTarget(texture);
            cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetGlobalFloat(k_Value, 1f);
            const int directions = 16;
            for (var d = -1; d < directions; d++)
            {
                // d = -1 : la forme elle-même ; ensuite décalée de la marge tout autour.
                var shift = Matrix4x4.identity;
                if (d >= 0)
                {
                    if (margin <= 0f) break;
                    var a = d * Mathf.PI * 2f / directions;
                    shift = Matrix4x4.Translate(new Vector3(Mathf.Cos(a) * margin, 0f, Mathf.Sin(a) * margin));
                }
                cmd.SetGlobalMatrix(k_Matrix, toClip * shift * fromWorld);
                for (var s = 0; s < submeshes; s++) cmd.DrawRenderer(shape, m_Material, s, 0);
                foreach (var m in boxes) cmd.DrawMesh(cube, m, m_Material, 0, 0);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            return new Entry { Texture = texture, Rect = rect };
        }
    }
}
