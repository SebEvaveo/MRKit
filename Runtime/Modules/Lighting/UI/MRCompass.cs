using System;
using Evaveo.MRKit.Lighting;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Boussole et bouton soleil (Kit, 2026-11-10), layout <c>MRCompass.uxml</c> : une aiguille (<c>needle</c>) qui
    /// montre le nord du plateau par rapport au regard, et un bouton (<c>sun</c>, icône <c>sun-icon</c>) qui passe du
    /// jour à la nuit du <see cref="DayNightCycle"/> (et inversement). Sans cycle, le nord vient de
    /// <see cref="m_North"/> et le bouton ne fait que lever <see cref="SunClicked"/>.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRCompass : MonoBehaviour
    {
        [Tooltip("Cycle jour / nuit piloté (son nord sert à l'aiguille). Vide = cherché dans la scène en Play.")]
        [SerializeField] DayNightCycle m_Cycle;
        [Tooltip("Sans cycle : repère du nord (son +Z), tourné de « Décalage du nord ».")]
        [SerializeField] Transform m_North;
        [SerializeField] float m_NorthOffset;

        [Header("Icônes")]
        [SerializeField] Texture2D m_NeedleIcon;
        [SerializeField] Texture2D m_SunIcon;
        [SerializeField] Texture2D m_MoonIcon;

        [Header("Jour / nuit")]
        [Tooltip("Heure posée en passant à la nuit (y). Le retour au jour reprend l'heure quittée ; x ne sert que si la " +
                 "scène a démarré de nuit.")]
        [SerializeField] Vector2 m_DayNightHours = new Vector2(9f, 21.5f);
        [SerializeField] bool m_ShowSun = true;

        [Tooltip("L'aiguille se lit dans le repère du panneau (posé près de la table) et non par rapport au regard : elle ne " +
                 "tourne plus avec la tête. Haut de l'aiguille = haut du panneau s'il est couché, sinon la direction qui " +
                 "s'éloigne du lecteur à travers le panneau.")]
        [SerializeField] bool m_FixedToPanel;

        /// <summary>Levé à chaque appui sur le bouton soleil (après le changement d'heure s'il y a un cycle).</summary>
        public event Action SunClicked;

        UIDocument m_Document;
        Image m_Needle, m_SunIconImage;
        Button m_Sun;
        bool m_ShowingNight;
        float m_DayHour = -1f;

        void OnEnable()
        {
            m_Document = GetComponent<UIDocument>();
            var root = m_Document.rootVisualElement;
            if (root == null)
                return;
            m_Needle = root.Q<Image>("needle");
            m_Sun = root.Q<Button>("sun");
            m_SunIconImage = root.Q<Image>("sun-icon");
            if (m_Needle != null)
            {
                m_Needle.image = m_NeedleIcon;
                m_Needle.scaleMode = ScaleMode.ScaleToFit;
            }
            if (m_Sun != null)
            {
                m_Sun.clicked -= OnSun;
                m_Sun.clicked += OnSun;
                m_Sun.style.display = m_ShowSun ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (m_SunIconImage != null)
                m_SunIconImage.scaleMode = ScaleMode.ScaleToFit;
            ShowNight(false);
        }

        void OnDisable()
        {
            if (m_Sun != null)
                m_Sun.clicked -= OnSun;
        }

        void OnValidate()
        {
            if (isActiveAndEnabled && m_Document != null)
                OnEnable();
        }

        void Update()
        {
            if (!Application.isPlaying)
                return;
            if (m_Cycle == null)
                m_Cycle = FindAnyObjectByType<DayNightCycle>();
            var cam = MRButtonPanel.ResolveCamera();
            if (m_Needle != null && (cam != null || m_FixedToPanel))
            {
                Vector3 look;
                if (m_FixedToPanel)
                {
                    look = transform.up;
                    look.y = 0f;
                    if (look.sqrMagnitude < 0.09f)
                    {
                        look = transform.forward;
                        look.y = 0f;
                    }
                }
                else
                {
                    look = cam.transform.forward;
                    look.y = 0f;
                }
                Vector3 north = NorthDirection();
                if (look.sqrMagnitude > 1e-6f && north.sqrMagnitude > 1e-6f)
                    m_Needle.style.rotate = new Rotate(new Angle(Vector3.SignedAngle(look, north, Vector3.up), AngleUnit.Degree));
            }
            if (m_Cycle != null)
                ShowNight(m_Cycle.Night > 0.5f);
        }

        Vector3 NorthDirection()
        {
            if (m_Cycle != null)
                return m_Cycle.NorthDirection;
            Vector3 f = m_North != null ? m_North.forward : Vector3.forward;
            f = Quaternion.AngleAxis(m_NorthOffset, Vector3.up) * f;
            f.y = 0f;
            return f;
        }

        void ShowNight(bool night)
        {
            if (m_SunIconImage == null || (night == m_ShowingNight && m_SunIconImage.image != null))
                return;
            m_ShowingNight = night;
            m_SunIconImage.image = night && m_MoonIcon != null ? m_MoonIcon : m_SunIcon;
        }

        void OnSun()
        {
            if (m_Cycle != null)
            {
                // retour au jour = l'heure quittée en passant à la nuit (l'éclairage de départ de la scène), pas une
                // heure fixe : sinon 16 h dorée → nuit → 9 h, et la scène ne retrouve plus sa lumière
                if (m_Cycle.Night > 0.5f)
                    m_Cycle.Hour = m_DayHour >= 0f ? m_DayHour : m_DayNightHours.x;
                else
                {
                    m_DayHour = m_Cycle.Hour;
                    m_Cycle.Hour = m_DayNightHours.y;
                }
            }
            SunClicked?.Invoke();
        }
    }
}
