using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>Où va un panneau sur un écran plat (PC, navigateur, téléphone en paysage).</summary>
    public enum MRScreenSlot
    {
        /// <summary>Colonne à gauche de l'écran (les panneaux s'empilent depuis le haut).</summary>
        Left = 0,
        /// <summary>Colonne à droite.</summary>
        Right = 1,
        /// <summary>Tout l'écran, centré, le reste assombri (vidéos, quiz…).</summary>
        Fullscreen = 2,
        /// <summary>Pas montré sur écran.</summary>
        Hidden = 3,
        /// <summary>Position libre : ancre, pivot, décalage et taille donnés par la donnée.</summary>
        Free = 4,
    }

    /// <summary>
    /// Place d'un panneau sur un écran plat. Donnée de l'XP : le Kit ne fait que l'appliquer
    /// (<c>DesktopScreenUI</c>), il ne décide jamais où va un panneau.
    /// </summary>
    [Serializable]
    public sealed class MRScreenPlacement
    {
        [SerializeField, Tooltip("Colonne gauche / droite, plein écran, caché, ou position libre (champs ci-dessous).")]
        MRScreenSlot m_Slot = MRScreenSlot.Free;

        [SerializeField, Tooltip("Ordre dans la colonne (plus petit = plus haut).")]
        int m_Order;

        [SerializeField, Min(0f), Tooltip("Largeur de mise en page, en px, avant réduction à sa place (0 = colonne : celle de " +
                                          "l'écran ; libre : la largeur propre du panneau). À monter pour un panneau dessiné " +
                                          "grand pour le casque.")]
        float m_LayoutWidth;

        [SerializeField, Tooltip("Libre : point de l'écran où se pose le panneau. (0,0) = coin bas gauche, (1,1) = coin haut " +
                                 "droit, (0.5,0) = milieu du bas. Sur téléphone, mesuré dans la zone sûre (hors encoche).")]
        Vector2 m_ScreenAnchor = new(0.5f, 0f);

        [SerializeField, Tooltip("Libre : point du panneau posé sur l'ancre. (0,0) = son coin bas gauche, (0.5,0) = milieu de son bas.")]
        Vector2 m_Pivot = new(0.5f, 0f);

        [SerializeField, Tooltip("Libre : décalage en pixels d'écran depuis l'ancre (x vers la droite, y vers le haut).")]
        Vector2 m_Offset;

        [SerializeField, Tooltip("Libre : plus grande taille du panneau, en part de l'écran (largeur, hauteur). Il est réduit " +
                                 "pour y tenir, jamais agrandi au-delà du zoom maximal de l'écran.")]
        Vector2 m_MaxScreenSize = new(0.4f, 0.25f);

        public MRScreenSlot Slot { get => m_Slot; set => m_Slot = value; }
        public int Order { get => m_Order; set => m_Order = value; }
        public float LayoutWidth { get => m_LayoutWidth; set => m_LayoutWidth = Mathf.Max(0f, value); }
        public Vector2 ScreenAnchor { get => m_ScreenAnchor; set => m_ScreenAnchor = value; }
        public Vector2 Pivot { get => m_Pivot; set => m_Pivot = value; }
        public Vector2 Offset { get => m_Offset; set => m_Offset = value; }
        public Vector2 MaxScreenSize { get => m_MaxScreenSize; set => m_MaxScreenSize = value; }

        public MRScreenPlacement() { }

        public MRScreenPlacement(MRScreenSlot slot, int order = 0, float layoutWidth = 0f)
        {
            m_Slot = slot;
            m_Order = order;
            m_LayoutWidth = Mathf.Max(0f, layoutWidth);
        }

        /// <summary>Position libre : ancre et pivot (0..1, y vers le haut), plus grande part de l'écran.</summary>
        public static MRScreenPlacement At(Vector2 anchor, Vector2 pivot, Vector2 maxScreenSize, float layoutWidth = 0f) =>
            new(MRScreenSlot.Free, 0, layoutWidth) { m_ScreenAnchor = anchor, m_Pivot = pivot, m_MaxScreenSize = maxScreenSize };

        public MRScreenPlacement Clone() => (MRScreenPlacement)MemberwiseClone();
    }

    /// <summary>
    /// Placement d'un panneau par support plat : l'écran (PC, navigateur) et, si l'XP le veut, une place propre au
    /// téléphone (paysage uniquement ; sinon il reprend celle de l'écran). Le casque garde le placement de son
    /// propriétaire (bord du plateau, point d'intérêt…), qui est lui aussi un réglage de l'XP.
    /// </summary>
    [Serializable]
    public sealed class MRPanelLayoutData
    {
        [SerializeField, Tooltip("Place sur un écran de PC ou de navigateur.")]
        MRScreenPlacement m_Screen = new();

        [SerializeField, Tooltip("Coché : le téléphone (paysage, petit écran tactile) a sa propre place, ci-dessous. " +
                                 "Décoché : il reprend celle de l'écran.")]
        bool m_PhoneOwn;

        [SerializeField, Tooltip("Place sur le téléphone (paysage uniquement), utilisée si la case ci-dessus est cochée.")]
        MRScreenPlacement m_Phone = new();

        public MRScreenPlacement Screen { get => m_Screen; set => m_Screen = value ?? new MRScreenPlacement(); }
        public bool PhoneOwn { get => m_PhoneOwn; set => m_PhoneOwn = value; }
        public MRScreenPlacement Phone { get => m_Phone; set => m_Phone = value ?? new MRScreenPlacement(); }

        /// <summary>La place qui vaut sur l'appareil courant.</summary>
        public MRScreenPlacement Current => For(Evaveo.MRKit.Phone.PhoneMode.Active);

        public MRScreenPlacement For(bool phone) => phone && m_PhoneOwn && m_Phone != null ? m_Phone : m_Screen ?? new MRScreenPlacement();

        public MRPanelLayoutData() { }

        public MRPanelLayoutData(MRScreenPlacement screen, MRScreenPlacement phone = null)
        {
            m_Screen = screen ?? new MRScreenPlacement();
            m_PhoneOwn = phone != null;
            m_Phone = phone ?? new MRScreenPlacement();
        }

        public MRPanelLayoutData Clone() =>
            new() { m_Screen = m_Screen?.Clone() ?? new MRScreenPlacement(), m_PhoneOwn = m_PhoneOwn, m_Phone = m_Phone?.Clone() ?? new MRScreenPlacement() };
    }

    /// <summary>
    /// Placement d'un panneau du Kit (un <see cref="UIDocument"/>) sur les écrans plats : posé par l'XP sur ses propres
    /// panneaux (prefab, scène), ou par le composant qui crée le panneau à partir de ses champs (<see cref="Apply"/>).
    /// Sans lui, l'écran range le panneau à sa place par défaut et le signale dans la console.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MRPanelLayout : MonoBehaviour
    {
        [SerializeField] MRPanelLayoutData m_Layout = new();

        public MRPanelLayoutData Layout { get => m_Layout; set => m_Layout = value ?? new MRPanelLayoutData(); }

        /// <summary>Fermé par son propriétaire (ex. cartel sans point ouvert) : caché quel que soit son placement. Non sérialisé.</summary>
        public bool HiddenNow { get; set; }

        /// <summary>La place qui vaut maintenant, fermeture comprise.</summary>
        public MRScreenSlot SlotNow => HiddenNow ? MRScreenSlot.Hidden : m_Layout.Current.Slot;

        public MRScreenPlacement Current => m_Layout.Current;

        /// <summary>Le placement du panneau qui contient <paramref name="part"/> (sur l'objet de son document), créé au besoin.</summary>
        public static MRPanelLayout Of(Component part)
        {
            if (part == null)
                return null;
            var doc = part as UIDocument;
            if (doc == null) doc = part.GetComponentInChildren<UIDocument>(true);
            if (doc == null) doc = part.GetComponentInParent<UIDocument>(true);
            var host = doc != null ? doc.gameObject : part.gameObject;
            return host.TryGetComponent<MRPanelLayout>(out var layout) ? layout : host.AddComponent<MRPanelLayout>();
        }

        /// <summary>
        /// Donne au panneau qui contient <paramref name="part"/> le placement <paramref name="data"/> (une copie : la donnée
        /// de l'XP n'est jamais modifiée par le panneau).
        /// </summary>
        public static MRPanelLayout Apply(Component part, MRPanelLayoutData data)
        {
            var layout = Of(part);
            if (layout != null && data != null)
                layout.m_Layout = data.Clone();
            return layout;
        }

        /// <summary>Ferme / rouvre le panneau sur écran sans toucher à sa place.</summary>
        public static void SetHidden(Component part, bool hidden)
        {
            var layout = Of(part);
            if (layout != null)
                layout.HiddenNow = hidden;
        }
    }
}
