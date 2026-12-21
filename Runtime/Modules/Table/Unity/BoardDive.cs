using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Plongée à l'échelle : la maquette (<see cref="m_Content"/>) grandit autour d'un repère posé dans la scène (une rue,
    /// une place) jusqu'à <see cref="m_Scale"/> fois sa taille, et ce repère vient sous les pieds du joueur — on se retrouve
    /// debout dans la ville, à l'échelle réelle. <see cref="Surface"/> la ramène sur la table. Chaque casque plonge à sa
    /// propre place (le repère vient sous ses pieds). À brancher sur un état du contenu (<c>StateTarget</c>, événement
    /// <c>Entered</c> → <see cref="DiveAt"/> / <see cref="Surface"/>) pour que tout le groupe plonge ensemble.
    /// Pendant la plongée : objets de <see cref="m_HideDuring"/> cachés (guides, pupitre, panneaux), découpe de la table
    /// coupée (<c>_GMBoardClipOn</c>), plan lointain de la caméra repoussé.
    /// </summary>
    public sealed class BoardDive : MonoBehaviour
    {
        [Tooltip("Ce qui grandit : la maquette (pas la racine du plateau, qui porte guides et panneaux). Vide : cet objet.")]
        [SerializeField] Transform m_Content;

        [Tooltip("Facteur de plongée = 1 / échelle des modèles autour du repère. Maquette 1:830 dont les bâtiments sont grossis " +
                 "×6,2 à cet endroit : 830 / 6,2 ≈ 134 (830 donnerait des maisons 6 fois trop grandes).")]
        [SerializeField, Min(1f)] float m_Scale = 830f;

        [Tooltip("Durée de la descente et de la remontée (s).")]
        [SerializeField, Range(0.1f, 10f)] float m_Duration = 2.5f;

        [Tooltip("Tourner la maquette pour que l'avant (Z) du repère soit devant le joueur.")]
        [SerializeField] bool m_FaceMarker = true;

        [Tooltip("Sol du joueur, si on le connaît (transform au sol). Vide : hauteur des yeux ci-dessous sous la caméra.")]
        [SerializeField] Transform m_Floor;

        [Tooltip("Hauteur des yeux au-dessus du sol de la scène plongée (m) : un adulte debout ≈ 1,7.")]
        [SerializeField, Range(0.5f, 2.2f)] float m_EyeHeight = 1.7f;

        [Tooltip("Plan lointain de la caméra pendant la plongée (m) ; 0 = inchangé.")]
        [SerializeField, Min(0f)] float m_FarClip = 3000f;

        [Tooltip("Cachés pendant la plongée (guides à taille réelle, pupitre, panneaux posés sur la table…).")]
        [SerializeField] List<GameObject> m_HideDuring = new();

        [Tooltip("Groupes dont les enfants sont grossis sur la table (personnages) : ramenés à taille réelle pendant la plongée.")]
        [SerializeField] List<Transform> m_Oversized = new();

        [Tooltip("Facteur appliqué à ces enfants une fois plongé (taille réelle / taille qu'ils auraient sans correction).")]
        [SerializeField, Range(0.01f, 1f)] float m_OversizedFactor = 1f;

        [Tooltip("Ciel pendant la plongée (matériau Skybox) : cache la pièce réelle (passthrough). Vide = pas de ciel.")]
        [SerializeField] Material m_Sky;

        [Tooltip("Le ciel tourne avec la maquette (propriété _Rotation d'une skybox Cubemap) : un soleil peint dans le ciel, cuit dans le repère de la maquette, reste aligné sur sa lumière quelle que soit l'orientation de la table.")]
        [SerializeField] bool m_SkyFollowsContent = true;

        static readonly int k_ClipOn = Shader.PropertyToID("_GMBoardClipOn");

        Vector3 m_RestPos;
        Quaternion m_RestRot;
        Vector3 m_RestScale;
        bool m_HasRest;
        Transform m_Marker;
        float m_DiveScale = 830f;       // facteur de la plongée en cours (repère, sinon m_Scale)
        float m_DiveOversized = 1f;
        Vector3 m_MarkerLocal;    // repère dans l'espace de la maquette au repos
        Vector3 m_MarkerStart;    // repère en monde au départ
        Vector3 m_Target;         // sous les pieds du joueur
        float m_Yaw;
        float m_T;                // 0 = sur la table, 1 = plongé
        float m_Goal;
        readonly List<GameObject> m_Hidden = new();
        readonly List<(Transform t, Vector3 scale, bool point)> m_Resized = new();
        bool m_Entered;
        float m_SavedFar = -1f;
        float m_SavedClip;
        Camera m_Camera;
        bool m_SkySaved;
        CameraClearFlags m_SavedClear;
        Color m_SavedBackground;
        Material m_SavedSky;
        Material m_SkyInstance;   // copie du ciel (rotation propre à cette plongée, l'asset n'est pas modifié)
        static readonly int k_SkyRotation = Shader.PropertyToID("_Rotation");

        Transform Content => m_Content != null ? m_Content : transform;

        /// <summary>Plongé, ou en train de descendre / remonter.</summary>
        public bool IsOpen => m_T > 0f || m_Goal > 0f;

        /// <summary>Plonge à l'échelle réelle avec <paramref name="marker"/> (sous la maquette) sous les pieds du joueur.</summary>
        public void DiveAt(Transform marker)
        {
            if (marker == null || !marker.IsChildOf(Content))
            {
                Debug.LogWarning($"BoardDive : repère {(marker != null ? marker.name : "vide")} absent de la maquette {Content.name}.");
                return;
            }
            m_Camera = Camera.main;
            if (m_Camera == null)
            {
                Debug.LogWarning("BoardDive : pas de caméra principale.");
                return;
            }
            var c = Content;
            if (!m_HasRest || m_T <= 0f)
            {
                m_RestPos = c.localPosition;
                m_RestRot = c.localRotation;
                m_RestScale = c.localScale;
                m_HasRest = true;
            }
            Pose(0f);   // mesures sur la maquette au repos
            m_Marker = marker;
            var settings = marker.GetComponent<BoardDiveMarker>();
            m_DiveScale = settings != null && settings.Scale >= 1f ? settings.Scale : m_Scale;
            m_DiveOversized = settings != null && settings.OversizedFactor > 0f ? settings.OversizedFactor : m_OversizedFactor;
            m_MarkerLocal = c.InverseTransformPoint(marker.position);
            m_MarkerStart = marker.position;
            var cam = m_Camera.transform;
            // Les yeux du joueur restent à leur hauteur : le sol de la scène est posé m_EyeHeight plus bas. (L'origine du rig
            // n'est pas fiable : en suivi « Device » elle est à hauteur de tête, le joueur aurait le visage au ras du sol.)
            var floor = m_Floor != null ? m_Floor.position.y : cam.position.y - m_EyeHeight;
            m_Target = new Vector3(cam.position.x, floor, cam.position.z);
            Debug.Log($"BoardDive : plongée sur {marker.name}, facteur {m_DiveScale:0}, caméra y {cam.position.y:0.00}, sol de la scène y {floor:0.00} " +
                      $"(yeux à {cam.position.y - floor:0.00} m), repère au départ y {marker.position.y:0.00}" + (m_Floor != null ? $", sol donné {m_Floor.name}" : ""));
            m_Yaw = 0f;
            if (m_FaceMarker)
            {
                var from = Vector3.ProjectOnPlane(marker.forward, Vector3.up);
                var to = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
                if (from.sqrMagnitude > 1e-6f && to.sqrMagnitude > 1e-6f) m_Yaw = Vector3.SignedAngle(from, to, Vector3.up);
            }
            Pose(m_T);
            m_Goal = 1f;
            Enter();
        }

        /// <summary>Remonte : la maquette revient sur la table.</summary>
        public void Surface()
        {
            if (m_Goal <= 0f && m_T <= 0f) return;
            m_Goal = 0f;
        }

        void Update()
        {
            if (m_Marker == null) return;
            if (Mathf.Approximately(m_T, m_Goal))
            {
                // Remonté avant même d'avoir commencé à descendre : ce que la plongée cachait revient quand même.
                if (m_T <= 0f && m_Entered) Leave();
                return;
            }
            m_T = Mathf.MoveTowards(m_T, m_Goal, Time.deltaTime / m_Duration);
            Pose(m_T);
            if (m_T <= 0f && m_Goal <= 0f) Leave();
        }

        void Pose(float t)
        {
            var c = Content;
            var s = Mathf.SmoothStep(0f, 1f, t);
            // Points d'intérêt posés dans la maquette : réduits à rien (ils grossiraient avec elle et barreraient la vue).
            foreach (var (item, scale, point) in m_Resized)
                if (item != null) item.localScale = scale * (point ? (1f - s) / Mathf.Pow(m_DiveScale, s) : Mathf.Pow(m_DiveOversized, s));
            if (s <= 0f || m_Marker == null)
            {
                c.localPosition = m_RestPos;
                c.localRotation = m_RestRot;
                c.localScale = m_RestScale;
                return;
            }
            // Échelle en progression géométrique (la descente paraît régulière), le repère glisse de sa place vers les pieds.
            var k = Mathf.Pow(m_DiveScale, s);
            var parent = c.parent;
            var parentRot = parent != null ? parent.rotation : Quaternion.identity;
            var worldRest = parentRot * m_RestRot;
            var worldRot = Quaternion.Euler(0f, m_Yaw * s, 0f) * worldRest;
            var localRot = Quaternion.Inverse(parentRot) * worldRot;
            var localScale = m_RestScale * k;
            var markerWorld = Vector3.Lerp(m_MarkerStart, m_Target, s);
            var markerInParent = parent != null ? parent.InverseTransformPoint(markerWorld) : markerWorld;
            c.localRotation = localRot;
            c.localScale = localScale;
            c.localPosition = markerInParent - localRot * Vector3.Scale(localScale, m_MarkerLocal);
            AlignSky();
        }

        void AlignSky()
        {
            if (m_SkyInstance == null || !m_SkyInstance.HasProperty(k_SkyRotation)) return;
            m_SkyInstance.SetFloat(k_SkyRotation, Content.rotation.eulerAngles.y);
        }

        void Enter()
        {
            if (m_Entered) return;
            m_Entered = true;
            foreach (var go in m_HideDuring)
                if (go != null && go.activeSelf)
                {
                    go.SetActive(false);
                    m_Hidden.Add(go);
                }
            foreach (var group in m_Oversized)
                if (group != null)
                    foreach (Transform item in group) m_Resized.Add((item, item.localScale, false));
            foreach (var target in Content.GetComponentsInChildren<Evaveo.MRKit.Core.Modules.IPointerTarget>(true))
                if (target is Component point) m_Resized.Add((point.transform, point.transform.localScale, true));
            m_SavedClip = Shader.GetGlobalFloat(k_ClipOn);
            Shader.SetGlobalFloat(k_ClipOn, 0f);
            if (m_FarClip > 0f && m_Camera != null && m_SavedFar < 0f)
            {
                m_SavedFar = m_Camera.farClipPlane;
                m_Camera.farClipPlane = Mathf.Max(m_SavedFar, m_FarClip);
            }
            if (m_Sky != null && m_Camera != null && !m_SkySaved)
            {
                m_SkySaved = true;
                m_SavedClear = m_Camera.clearFlags;
                m_SavedBackground = m_Camera.backgroundColor;
                m_SavedSky = RenderSettings.skybox;
                m_SkyInstance = m_SkyFollowsContent ? new Material(m_Sky) { name = m_Sky.name + " (plongée)", hideFlags = HideFlags.DontSave } : null;
                RenderSettings.skybox = m_SkyInstance != null ? m_SkyInstance : m_Sky;
                AlignSky();
                m_Camera.clearFlags = CameraClearFlags.Skybox;   // fond opaque : la pièce réelle ne transparaît plus
            }
        }

        void Leave()
        {
            if (!m_Entered) return;
            m_Entered = false;
            m_Resized.Clear();   // Pose(0) les a déjà remis à leur taille de table
            foreach (var go in m_Hidden)
                if (go != null) go.SetActive(true);
            m_Hidden.Clear();
            Shader.SetGlobalFloat(k_ClipOn, m_SavedClip);
            if (m_SavedFar >= 0f && m_Camera != null) m_Camera.farClipPlane = m_SavedFar;
            m_SavedFar = -1f;
            if (m_SkySaved)
            {
                m_SkySaved = false;
                RenderSettings.skybox = m_SavedSky;
                if (m_SkyInstance != null) Destroy(m_SkyInstance);
                m_SkyInstance = null;
                if (m_Camera != null)
                {
                    m_Camera.clearFlags = m_SavedClear;
                    m_Camera.backgroundColor = m_SavedBackground;
                }
            }
        }

        void OnDisable()
        {
            if (!m_HasRest) return;
            m_T = m_Goal = 0f;
            Pose(0f);
            Leave();
        }
    }
}
