using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Volées d'oiseaux au-dessus d'une maquette (Kit, 2026-12-08, tiré d'<c>EgypteBirds</c>) : chaque volée tourne en
    /// cercles larges autour de son centre. À poser sur un enfant du plateau : tout est dans l'espace local de cet
    /// objet, les oiseaux suivent donc le déplacement et l'échelle du plateau.
    /// <para>
    /// Le code ne fait que placer et orienter le prefab <see cref="m_Prefab"/> ; le battement d'ailes est dans le shader
    /// (ex. option « Battement d'ailes » de la DA Aquarelle, ou <c>SH_EgypteBird</c>), qui lit la phase propre à chaque
    /// oiseau dans <c>_Phase</c> (bloc de propriétés posé ici une fois).
    /// </para>
    /// <para>
    /// Hors Play, les oiseaux sont aussi montrés (objets non enregistrés, cachés de la hiérarchie) et refaits à chaque
    /// réglage : on règle les volées en voyant le résultat. Ils bougent quand la vue Scene se redessine (« Always
    /// Refresh » pour une animation continue). Ce sont des objets mobiles : jamais cuits, ombre temps réel.
    /// </para>
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("MRKit/Volées d'oiseaux")]
    public sealed class BirdFlocks : MonoBehaviour
    {
        [Serializable]
        public sealed class Flock
        {
            public string Name = "Volée";
            [Tooltip("Centre du cercle (espace local de cet objet).")] public Vector3 Center;
            [Tooltip("Rayon moyen du cercle.")] public float Radius = 0.2f;
            [Tooltip("Écart de rayon d'un oiseau à l'autre (0..1).")] [Range(0f, 1f)] public float Spread = 0.35f;
            [Tooltip("Hauteur au-dessus du centre, min et max.")] public Vector2 Height = new Vector2(0.15f, 0.25f);
            [Min(0)] public int Count = 4;
            [Tooltip("Vitesse de vol (unités locales par seconde).")] public float Speed = 0.03f;
            [Tooltip("Sens de rotation : vrai = horaire vu de dessus.")] public bool Clockwise;
        }

        [SerializeField] GameObject m_Prefab;
        [SerializeField] Flock[] m_Flocks = Array.Empty<Flock>();
        [SerializeField, Tooltip("Échelle du prefab (son envergure × cette valeur = envergure dans cet objet).")] float m_Scale = 0.03f;
        [SerializeField, Tooltip("Tangage vertical, en part du rayon.")] [Range(0f, 0.2f)] float m_Bob = 0.04f;
        [SerializeField, Tooltip("Inclinaison dans les virages (degrés).")] float m_Bank = 22f;
        [SerializeField] int m_Seed = 1250;
        [SerializeField, Tooltip("Montrer les oiseaux hors Play (non enregistrés).")] bool m_PreviewInEditor = true;

        static readonly int k_Phase = Shader.PropertyToID("_Phase");

        readonly List<(Transform t, BirdOrbit orbit)> m_Birds = new();
        bool m_Dirty = true;

        public int BirdCount => m_Birds.Count;

        void OnEnable() => m_Dirty = true;
        void OnDisable() => Clear();
        void OnValidate() => m_Dirty = true;

        void Update()
        {
            if (m_Dirty) Rebuild();
            var time = Application.isPlaying ? Time.time : (float)(Time.realtimeSinceStartupAsDouble % 3600.0);
            foreach (var (t, orbit) in m_Birds)
            {
                if (t == null) { m_Dirty = true; continue; }
                t.localPosition = orbit.PositionAt(time);
                t.localRotation = orbit.RotationAt(time, m_Bank);
            }
        }

        void Rebuild()
        {
            m_Dirty = false;
            Clear();
            if (m_Prefab == null) return;
            if (!Application.isPlaying && !ShowInEditor()) return;
            var rng = new System.Random(m_Seed);
            float R() => (float)rng.NextDouble();
            foreach (var f in m_Flocks)
            {
                if (f == null) continue;
                for (var i = 0; i < f.Count; i++)
                {
                    var go = Instantiate(m_Prefab, transform, false);
                    go.name = $"{m_Prefab.name}_{f.Name}_{i}";
                    if (!Application.isPlaying) go.hideFlags = HideFlags.HideAndDontSave;
                    go.transform.localScale = Vector3.one * m_Scale;
                    var r = Mathf.Max(1e-4f, f.Radius * (1f + (R() * 2f - 1f) * f.Spread));
                    var orbit = new BirdOrbit
                    {
                        Center = f.Center + new Vector3(R() * 2f - 1f, 0f, R() * 2f - 1f) * f.Radius * 0.25f,
                        Radius = r,
                        Ellipse = Mathf.Lerp(0.75f, 1f, R()),
                        Height = Mathf.Lerp(f.Height.x, f.Height.y, R()),
                        Bob = f.Radius * m_Bob * Mathf.Lerp(0.5f, 1.5f, R()),
                        Omega = f.Speed * Mathf.Lerp(0.85f, 1.15f, R()) / r * (f.Clockwise ? -1f : 1f),
                        StartAngle = R() * Mathf.PI * 2f,
                        Phase = R() * Mathf.PI * 2f,
                    };
                    // phase du battement propre à l'oiseau, fixe (tirée de la position, elle changeait pendant le vol)
                    var block = new MaterialPropertyBlock();
                    block.SetFloat(k_Phase, R() * Mathf.PI * 2f);
                    foreach (var rend in go.GetComponentsInChildren<Renderer>(true)) rend.SetPropertyBlock(block);
                    m_Birds.Add((go.transform, orbit));
                }
            }
        }

        bool ShowInEditor()
        {
            if (!m_PreviewInEditor) return false;
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(this)) return false;
            if (UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(gameObject) != null) return false;
            if (UnityEditor.BuildPipeline.isBuildingPlayer) return false;
#endif
            return gameObject.scene.IsValid();
        }

        void Clear()
        {
            foreach (var (t, _) in m_Birds)
                if (t != null)
                {
                    if (Application.isPlaying) Destroy(t.gameObject);
                    else DestroyImmediate(t.gameObject);
                }
            m_Birds.Clear();
        }
    }
}
