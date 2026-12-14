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

        [Tooltip("Facteur de plongée : le dénominateur de l'échelle de la maquette (830 pour 1:830) = échelle réelle.")]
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

        static readonly int k_ClipOn = Shader.PropertyToID("_GMBoardClipOn");

        Vector3 m_RestPos;
        Quaternion m_RestRot;
        Vector3 m_RestScale;
        bool m_HasRest;
        Transform m_Marker;
        Vector3 m_MarkerLocal;    // repère dans l'espace de la maquette au repos
        Vector3 m_MarkerStart;    // repère en monde au départ
        Vector3 m_Target;         // sous les pieds du joueur
        float m_Yaw;
        float m_T;                // 0 = sur la table, 1 = plongé
        float m_Goal;
        readonly List<GameObject> m_Hidden = new();
        float m_SavedFar = -1f;
        float m_SavedClip;
        Camera m_Camera;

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
            m_MarkerLocal = c.InverseTransformPoint(marker.position);
            m_MarkerStart = marker.position;
            var cam = m_Camera.transform;
            // Les yeux du joueur restent à leur hauteur : le sol de la scène est posé m_EyeHeight plus bas. (L'origine du rig
            // n'est pas fiable : en suivi « Device » elle est à hauteur de tête, le joueur aurait le visage au ras du sol.)
            var floor = m_Floor != null ? m_Floor.position.y : cam.position.y - m_EyeHeight;
            m_Target = new Vector3(cam.position.x, floor, cam.position.z);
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
            if (m_Marker == null || Mathf.Approximately(m_T, m_Goal)) return;
            m_T = Mathf.MoveTowards(m_T, m_Goal, Time.deltaTime / m_Duration);
            Pose(m_T);
            if (m_T <= 0f && m_Goal <= 0f) Leave();
        }

        void Pose(float t)
        {
            var c = Content;
            var s = Mathf.SmoothStep(0f, 1f, t);
            if (s <= 0f || m_Marker == null)
            {
                c.localPosition = m_RestPos;
                c.localRotation = m_RestRot;
                c.localScale = m_RestScale;
                return;
            }
            // Échelle en progression géométrique (la descente paraît régulière), le repère glisse de sa place vers les pieds.
            var k = Mathf.Pow(m_Scale, s);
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
        }

        void Enter()
        {
            if (m_Hidden.Count > 0) return;
            foreach (var go in m_HideDuring)
                if (go != null && go.activeSelf)
                {
                    go.SetActive(false);
                    m_Hidden.Add(go);
                }
            m_SavedClip = Shader.GetGlobalFloat(k_ClipOn);
            Shader.SetGlobalFloat(k_ClipOn, 0f);
            if (m_FarClip > 0f && m_Camera != null && m_SavedFar < 0f)
            {
                m_SavedFar = m_Camera.farClipPlane;
                m_Camera.farClipPlane = Mathf.Max(m_SavedFar, m_FarClip);
            }
        }

        void Leave()
        {
            foreach (var go in m_Hidden)
                if (go != null) go.SetActive(true);
            m_Hidden.Clear();
            Shader.SetGlobalFloat(k_ClipOn, m_SavedClip);
            if (m_SavedFar >= 0f && m_Camera != null) m_Camera.farClipPlane = m_SavedFar;
            m_SavedFar = -1f;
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
