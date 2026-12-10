using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Desktop
{
    /// <summary>Where a panel goes on the screen in the desktop (WebGL) variant.</summary>
    public enum DesktopSlot
    {
        /// <summary>Column on the left side of the screen (panels stack from the top).</summary>
        Left,
        /// <summary>Column on the right side.</summary>
        Right,
        /// <summary>Over the whole screen, centred, the rest dimmed (videos, quiz…).</summary>
        Fullscreen,
        /// <summary>Not shown in the desktop variant.</summary>
        Hidden,
        /// <summary>
        /// Free position, given by the XP's own data on its <see cref="DesktopDock"/> (screen anchor, pivot, largest size):
        /// each XP lays its panels out as it wants, the Kit only applies it.
        /// </summary>
        Free,
    }

    /// <summary>
    /// Says where a kit panel (a <see cref="UIDocument"/>) goes in the desktop variant (<see cref="DesktopScreenUI"/>).
    /// Optional: a panel without it goes to <see cref="DesktopScreenUI"/>'s default side. An XP can change the slot at
    /// runtime (<see cref="Set"/>), e.g. a step panel that goes fullscreen while it shows a video.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DesktopDock : MonoBehaviour
    {
        [SerializeField, Tooltip("Where this panel goes on the screen in the browser (WebGL) variant.")]
        DesktopSlot m_Slot = DesktopSlot.Right;

        [SerializeField, Tooltip("Order inside the column (smaller = higher).")]
        int m_Order;

        [SerializeField, Min(0f), Tooltip("Largeur de mise en page en colonne, en px, avant réduction à la colonne (0 = celle " +
                                          "de DesktopScreenUI). À monter pour un panneau dessiné grand pour le casque.")]
        float m_LayoutWidth;

        [Header("Position libre (Slot = Free)")]
        [SerializeField, Tooltip("Point de l'écran où se pose le panneau : (0,0) = coin bas gauche, (1,1) = coin haut droit, " +
                                 "(0.5,0) = milieu du bas.")]
        Vector2 m_ScreenAnchor = new(0.5f, 0f);

        [SerializeField, Tooltip("Point du panneau posé sur l'ancre : (0,0) = son coin bas gauche, (0.5,0) = milieu de son bas.")]
        Vector2 m_Pivot = new(0.5f, 0f);

        [SerializeField, Tooltip("Décalage en pixels d'écran depuis l'ancre (x vers la droite, y vers le haut), en plus de la marge.")]
        Vector2 m_Offset;

        [SerializeField, Tooltip("Taille la plus grande du panneau, en part de l'écran (largeur, hauteur) : il est réduit pour " +
                                 "tenir dedans, jamais agrandi au-delà du zoom max de DesktopScreenUI.")]
        Vector2 m_MaxScreenSize = new(0.4f, 0.25f);

        public Vector2 ScreenAnchor { get => m_ScreenAnchor; set => m_ScreenAnchor = value; }
        public Vector2 Pivot { get => m_Pivot; set => m_Pivot = value; }
        public Vector2 Offset { get => m_Offset; set => m_Offset = value; }
        public Vector2 MaxScreenSize { get => m_MaxScreenSize; set => m_MaxScreenSize = value; }

        public DesktopSlot Slot { get => m_Slot; set => m_Slot = value; }
        public float LayoutWidth { get => m_LayoutWidth; set => m_LayoutWidth = value; }
        public int Order { get => m_Order; set => m_Order = value; }

        /// <summary>Docks the panel holding <paramref name="part"/> (its <see cref="UIDocument"/>). No-op outside desktop mode.</summary>
        public static void Set(Component part, DesktopSlot slot, int order = 0) => Set(part, slot, order, -1f);

        /// <param name="layoutWidth">Largeur de mise en page en colonne (px) ; négatif = inchangée.</param>
        public static void Set(Component part, DesktopSlot slot, int order, float layoutWidth)
        {
            if (!DesktopMode.FlatScreen || part == null)
                return;
            var doc = part as UIDocument;
            if (doc == null)
                doc = part.GetComponentInChildren<UIDocument>(true);
            if (doc == null)
                doc = part.GetComponentInParent<UIDocument>(true);
            var host = doc != null ? doc.gameObject : part.gameObject;
            if (!host.TryGetComponent<DesktopDock>(out var dock))
                dock = host.AddComponent<DesktopDock>();
            dock.m_Slot = slot;
            dock.m_Order = order;
            if (layoutWidth >= 0f) dock.m_LayoutWidth = layoutWidth;
        }
    }
}
