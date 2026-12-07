using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Flow;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Logo Evaveo en tête du panneau d'accueil du Kit (2026-11-27, Seb : « au début, lors du choix de rôle »).
    /// Le panneau (<c>MRWelcomePanel.uxml</c>) reste celui du Kit, ce composant y pose une image
    /// en haut à droite (position absolue : le texte ne bouge pas), visible aux étapes choisies (par défaut le choix du
    /// rôle). Réinsérée si le panneau est reconstruit (désactivé / réactivé).
    /// </summary>
    public sealed class MRWelcomeLogo : MonoBehaviour
    {
        const string k_Name = "mr-welcome-logo";

        [SerializeField, Tooltip("XpBootstrap de la scène : donne l'étape de l'accueil.")]
        XpBootstrap m_Bootstrap;

        [SerializeField, Tooltip("UIDocument du panneau d'accueil (celui de XpBootstrap).")]
        UIDocument m_WelcomePanel;

        [SerializeField, Tooltip("Logo affiché (sans texte noir : le panneau est sombre).")]
        Texture2D m_Logo;

        [SerializeField, Tooltip("Hauteur du logo, en pixels du panneau (largeur selon ses proportions).")]
        float m_Height = 110f;

        [SerializeField, Tooltip("Écart au bord haut du panneau, en pixels.")]
        float m_Top = 8f;

        [SerializeField, Tooltip("Écart au bord droit du panneau, en pixels.")]
        float m_Right = 8f;

        [SerializeField, Tooltip("Afficher aussi pendant les étapes avant le rôle (autorisations, recherche de la table).")]
        bool m_ShowBeforeRole;

        Image m_Image;

        void LateUpdate()
        {
            if (m_Bootstrap == null || m_WelcomePanel == null || m_Logo == null || m_Bootstrap.Pipeline == null)
                return;
            if (!m_WelcomePanel.isActiveAndEnabled)
                return;
            var panel = m_WelcomePanel.rootVisualElement?.Q("panel");
            if (panel == null)
                return;   // Admin panel shown, or tree not built yet.

            if (m_Image == null || m_Image.parent != panel)
            {
                m_Image = new Image { name = k_Name, image = m_Logo, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                // Absolute: in the top-right corner, over the panel, without pushing its content down.
                m_Image.style.position = Position.Absolute;
                m_Image.style.top = m_Top;
                m_Image.style.right = m_Right;
                m_Image.style.height = m_Height;
                m_Image.style.width = m_Height * m_Logo.width / Mathf.Max(1, m_Logo.height);
                panel.Add(m_Image);
            }

            // Logo shown on the role choice, and before it if asked (permissions, table); hidden after.
            var pipeline = m_Bootstrap.Pipeline;
            var phase = pipeline.Finished || pipeline.Current == null ? StartupPhase.Content : pipeline.Current.Phase;
            var visible = phase == StartupPhase.Session || (m_ShowBeforeRole && phase < StartupPhase.Session);
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (m_Image.style.display != display)
                m_Image.style.display = display;
        }
    }
}
