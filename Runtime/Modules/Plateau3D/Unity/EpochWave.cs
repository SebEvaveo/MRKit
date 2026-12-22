using System;
using UnityEngine;

namespace Evaveo.MRKit.Plateau3D
{
    /// <summary>
    /// Changement d'époque spectaculaire (Kit Plateau3D) : la ville se replie vers le centre et redevient papier, l'époque
    /// change pendant que tout est à plat, puis la nouvelle ville pousse depuis le centre. À poser à côté du
    /// <see cref="CarteBoard"/> ; sans ce composant (ou désactivé), l'époque change d'un coup.
    /// Rendu : shader DA_Aquarelle, dans le repère du plateau (<c>AquarelleBoardSpace</c>) ; aucun objet n'est déplacé
    /// (batching statique et lumière cuite intacts). Rien ne bouge hors de l'emprise de la maquette (guides).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EpochWave : MonoBehaviour
    {
        [Tooltip("D'où la ville pousse (ex. le forum). Vide : le centre de la maquette.")]
        [SerializeField] Transform m_Center;
        [Tooltip("Demi-taille de la maquette (m, à la taille de table ; x et z). Au-delà rien ne bouge : guides debout autour de la table.")]
        [SerializeField] Vector2 m_HalfSize = new(0.87f, 0.62f);
        [Tooltip("Largeur du front (m) : petit = les bâtiments sortent un par un, grand = toute la ville ensemble.")]
        [SerializeField, Min(0.02f)] float m_Band = 0.35f;
        [Tooltip("Durée du repli de l'ancienne ville (s).")]
        [SerializeField, Range(0.05f, 3f)] float m_FoldSeconds = 0.7f;
        [Tooltip("Durée de la pousse de la nouvelle ville (s).")]
        [SerializeField, Range(0.1f, 6f)] float m_GrowSeconds = 1.8f;
        [Tooltip("Dépassement en fin de pousse (0 = aucun) : le bâtiment monte un peu trop haut, puis se pose.")]
        [SerializeField, Range(0f, 3f)] float m_Overshoot = 1.2f;

        static readonly int s_On = Shader.PropertyToID("_AquaRiseOn");
        static readonly int s_Rise = Shader.PropertyToID("_AquaRise");
        static readonly int s_Overshoot = Shader.PropertyToID("_AquaRiseOvershoot");
        static readonly int s_HalfSize = Shader.PropertyToID("_AquaRiseHalfSize");
        static readonly int s_WorldToBoard = Shader.PropertyToID("_AquaBoardWorldToLocal");

        Action m_Swap;
        float m_T = 1f;    // 0 = à plat, 1 = debout

        /// <summary>Vrai pendant le repli de l'ancienne ville ou la pousse de la nouvelle.</summary>
        public bool Running => m_Swap != null || m_T < 1f;

        /// <summary>Replie la ville, appelle <paramref name="swap"/> une fois tout à plat, puis la fait pousser.</summary>
        public void Run(Action swap)
        {
            m_Swap = swap;
            Publish();
        }

        void Update()
        {
            if (!Running) return;
            if (m_Swap != null)
            {
                m_T = Mathf.MoveTowards(m_T, 0f, Time.deltaTime / m_FoldSeconds);
                if (m_T <= 0f)
                {
                    var swap = m_Swap;
                    m_Swap = null;
                    swap();
                }
            }
            // Pas plus d'1/30 s par image : le changement d'époque peut coûter une image longue, la pousse ne doit pas la sauter.
            else m_T = Mathf.MoveTowards(m_T, 1f, Mathf.Min(Time.deltaTime, 1f / 30f) / m_GrowSeconds);
            Publish();
        }

        void Publish()
        {
            var center = m_Center != null ? m_Center.position : transform.position;
            var c = Shader.GetGlobalMatrix(s_WorldToBoard).MultiplyPoint3x4(center);
            var radius = new Vector2(m_HalfSize.x + Mathf.Abs(c.x), m_HalfSize.y + Mathf.Abs(c.z)).magnitude;   // le coin le plus lointain
            Shader.SetGlobalVector(s_Rise, new Vector4(c.x, c.z, m_T * (radius + m_Band), m_Band));
            Shader.SetGlobalVector(s_HalfSize, m_HalfSize);
            Shader.SetGlobalFloat(s_Overshoot, m_Overshoot);
            Shader.SetGlobalFloat(s_On, Running ? 1f : 0f);
        }

        void OnDisable()
        {
            var swap = m_Swap;
            m_Swap = null;
            m_T = 1f;
            Shader.SetGlobalFloat(s_On, 0f);
            swap?.Invoke();   // l'époque demandée est montrée quand même
        }
    }
}
