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

        public DesktopSlot Slot { get => m_Slot; set => m_Slot = value; }
        public float LayoutWidth { get => m_LayoutWidth; set => m_LayoutWidth = value; }
        public int Order { get => m_Order; set => m_Order = value; }

        /// <summary>Docks the panel holding <paramref name="part"/> (its <see cref="UIDocument"/>). No-op outside desktop mode.</summary>
        public static void Set(Component part, DesktopSlot slot, int order = 0) => Set(part, slot, order, -1f);

        /// <param name="layoutWidth">Largeur de mise en page en colonne (px) ; négatif = inchangée.</param>
        public static void Set(Component part, DesktopSlot slot, int order, float layoutWidth)
        {
            if (!DesktopMode.Active || part == null)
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
