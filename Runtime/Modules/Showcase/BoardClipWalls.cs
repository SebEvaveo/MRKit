using Evaveo.MRKit.Table;
using UnityEngine;

namespace Evaveo.MRKit.Showcase
{
    /// <summary>
    /// Strates sur les bords de la maquette découpée pendant le zoom (2026-11-24). La passe « BoardCap » de
    /// <c>SH_GizaTerrain</c> dessine la tranche du socle sur les parois de la fenêtre, mais un shader seul ne sait pas
    /// si le point de la paroi est sous le sol ou dans le vide : ce composant lui donne le profil du terrain le long des
    /// quatre parois (grille de hauteurs tirée une fois du mesh du terrain), en texture globale <c>_EgyCapProfile</c>
    /// (4 lignes : x+, x−, z+, z− ; valeur = hauteur du sol en y de la fenêtre normalisée de <see cref="BoardZoomPan"/>).
    /// <para>
    /// Aucun maillage ni collider créé (un MeshCollider sur ce terrain fait râler PhysX : triangles de plus de 500 m au
    /// fond du socle). Calcul seulement quand la découpe est active et que la maquette a bougé.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(1000)]   // après BoardZoomPan (LateUpdate), qui place la maquette
    public sealed class BoardClipWalls : MonoBehaviour
    {
        [SerializeField, Tooltip("Global shader du profil (texture 4 lignes : x+, x−, z+, z−).")]
        string m_ProfileProperty = "_BoardCapProfile";
        [SerializeField, Tooltip("Global shader 0/1 : profil actif.")]
        string m_ProfileOnProperty = "_BoardCapProfileOn";
        int k_Profile, k_ProfileOn;

        [SerializeField, Tooltip("Zoom du Kit dont on suit la fenêtre.")]
        BoardZoomPan m_Zoom;

        [SerializeField, Tooltip("Terrain (socle) dont on lit la surface (grille de hauteurs tirée de son mesh au démarrage).")]
        MeshFilter m_Terrain;

        [SerializeField, Range(16, 512), Tooltip("Échantillons par paroi.")]
        int m_Samples = 128;

        [SerializeField, Range(64, 1024), Tooltip("Résolution de la grille de hauteurs du terrain (cellules par côté).")]
        int m_GridSize = 512;

        float[] m_Heights;            // hauteur max de la surface (repère objet du terrain), NaN = pas de sol
        Vector2 m_GridMin, m_GridCell;
        Texture2D m_Texture;
        Color[] m_Pixels;
        Matrix4x4 m_LastPose;
        bool m_HadClip;

        void Start()
        {
            k_Profile = Shader.PropertyToID(m_ProfileProperty);
            k_ProfileOn = Shader.PropertyToID(m_ProfileOnProperty);
            if (m_Zoom == null || m_Terrain == null)
            {
                Debug.LogWarning($"[BoardClipWalls] {name} : zoom ou terrain non renseigné.", this);
                enabled = false;
                return;
            }
            BuildHeightGrid(m_Terrain.sharedMesh);
            m_Texture = new Texture2D(m_Samples, 4, TextureFormat.RFloat, false, true)
            {
                name = "BoardCapProfile", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            m_Pixels = new Color[m_Samples * 4];
            Shader.SetGlobalTexture(k_Profile, m_Texture);
        }

        void LateUpdate()
        {
            bool clip = m_Zoom.ClipActive;
            Shader.SetGlobalFloat(k_ProfileOn, clip ? 1f : 0f);
            if (!clip) { m_HadClip = false; return; }
            var pose = m_Terrain.transform.localToWorldMatrix;
            if (m_HadClip && pose == m_LastPose) return;
            m_LastPose = pose;
            m_HadClip = true;
            Compute();
        }

        /// <summary>Hauteur de surface (repère objet) par cellule : triangles orientés vers le haut, rastérisés, max.</summary>
        void BuildHeightGrid(Mesh mesh)
        {
            int n = m_GridSize;
            m_Heights = new float[n * n];
            for (int k = 0; k < m_Heights.Length; k++) m_Heights[k] = float.NaN;
            var b = mesh.bounds;
            m_GridMin = new Vector2(b.min.x, b.min.z);
            m_GridCell = new Vector2(Mathf.Max(b.size.x, 1e-3f) / (n - 1), Mathf.Max(b.size.z, 1e-3f) / (n - 1));
            var v = mesh.vertices;
            var t = mesh.triangles;
            for (int k = 0; k < t.Length; k += 3)
            {
                Vector3 a = v[t[k]], c1 = v[t[k + 1]], c2 = v[t[k + 2]];
                if (Mathf.Abs(Vector3.Cross(c1 - a, c2 - a).normalized.y) < 0.2f) continue;   // flancs, parois
                Vector2 pa = G(a), pb = G(c1), pc = G(c2);
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))));
                int x1 = Mathf.Min(n - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))));
                int z0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))));
                int z1 = Mathf.Min(n - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))));
                float den = (pb.y - pc.y) * (pa.x - pc.x) + (pc.x - pb.x) * (pa.y - pc.y);
                if (Mathf.Abs(den) < 1e-9f) continue;
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float w0 = ((pb.y - pc.y) * (x - pc.x) + (pc.x - pb.x) * (z - pc.y)) / den;
                        float w1 = ((pc.y - pa.y) * (x - pc.x) + (pa.x - pc.x) * (z - pc.y)) / den;
                        float w2 = 1f - w0 - w1;
                        if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                        float h = w0 * a.y + w1 * c1.y + w2 * c2.y;
                        int idx = z * n + x;
                        if (float.IsNaN(m_Heights[idx]) || h > m_Heights[idx]) m_Heights[idx] = h;
                    }
            }
        }

        Vector2 G(Vector3 p) => new Vector2((p.x - m_GridMin.x) / m_GridCell.x, (p.z - m_GridMin.y) / m_GridCell.y);

        /// <summary>Hauteur de surface (repère objet) en (x, z) objet, bilinéaire ; NaN hors terrain.</summary>
        float SurfaceAt(float x, float z)
        {
            int n = m_GridSize;
            float gx = (x - m_GridMin.x) / m_GridCell.x, gz = (z - m_GridMin.y) / m_GridCell.y;
            int ix = Mathf.FloorToInt(gx), iz = Mathf.FloorToInt(gz);
            if (ix < 0 || iz < 0 || ix >= n - 1 || iz >= n - 1) return float.NaN;
            float fx = gx - ix, fz = gz - iz, sum = 0f, wsum = 0f;
            for (int k = 0; k < 4; k++)
            {
                int dx = k & 1, dz = k >> 1;
                float h = m_Heights[(iz + dz) * n + ix + dx];
                if (float.IsNaN(h)) continue;
                float w = (dx == 1 ? fx : 1f - fx) * (dz == 1 ? fz : 1f - fz) + 1e-5f;
                sum += h * w; wsum += w;
            }
            return wsum > 0f ? sum / wsum : float.NaN;
        }

        void Compute()
        {
            var w = m_Zoom.Window;
            var half = m_Zoom.ClipHalfSize;
            float bottom = m_Zoom.ClipBottom;
            var rot = w.rotation;
            var inv = Quaternion.Inverse(rot);
            var origin = w.position;
            var terrain = m_Terrain.transform;
            for (int row = 0; row < 4; row++)
            {
                for (int i = 0; i < m_Samples; i++)
                {
                    float u = (i + 0.5f) / m_Samples * 2f - 1f;
                    // lignes : x = +1, x = −1, z = +1, z = −1 ; u court le long de l'autre axe (z pour x, x pour z)
                    Vector3 local = row switch
                    {
                        0 => new Vector3(half.x, 0f, u * half.y),
                        1 => new Vector3(-half.x, 0f, u * half.y),
                        2 => new Vector3(u * half.x, 0f, half.y),
                        _ => new Vector3(u * half.x, 0f, -half.y),
                    };
                    var q = terrain.InverseTransformPoint(origin + rot * local);
                    float h = SurfaceAt(q.x, q.z);
                    float y = -1000f;   // pas de sol : aucune tranche
                    if (!float.IsNaN(h))
                        y = (inv * (terrain.TransformPoint(new Vector3(q.x, h, q.z)) - origin)).y / bottom;
                    m_Pixels[row * m_Samples + i] = new Color(y, 0f, 0f, 1f);
                }
            }
            m_Texture.SetPixels(m_Pixels);
            m_Texture.Apply(false);
        }

        void OnDisable() => Shader.SetGlobalFloat(k_ProfileOn, 0f);

        void OnDestroy()
        {
            if (m_Texture != null) Destroy(m_Texture);
        }
    }
}
