using Evaveo.MRKit.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Bulle de dialogue d'un guide : panneau UI Toolkit fixe au milieu de la table, au-dessus du plateau (défaut), ou à
    /// côté de lui, ou au-dessus de sa tête (<see cref="m_Placement"/>), au thème de la fiche, dont le texte
    /// apparaît au rythme de la voix (<see cref="GuideCaption"/>). Posée par <see cref="ContentGuideView"/> depuis le
    /// prefab <c>Resources/PF_GuideBubble</c> (réglages modifiables là), ou à la main sous l'ancrage d'un guide pour une
    /// place ou une taille propre à ce guide. Un guide sans personnage (voix seule) : la bulle prend la pose de son
    /// ancrage, posé et incliné à la main dans la maquette.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class GuideBubble : MonoBehaviour
    {
        public enum Placement { Beside, AboveHead, AboveTable }

        [Tooltip("À côté : à hauteur du visage, du côté de la table vu du casque (on la voit tout de suite). Au-dessus : au-dessus de la tête. Au-dessus de la table : fixe au milieu du plateau, sans jamais pivoter avec la tête (en réalité mixte, un panneau qui suit le regard gêne).")]
        [SerializeField] Placement m_Placement = Placement.AboveTable;
        [Tooltip("Au-dessus de la table : hauteur minimale du bas de la bulle au-dessus du plateau (m), pour ne pas cacher la maquette.")]
        [SerializeField, Range(0.2f, 1.5f)] float m_AboveTable = 0.7f;
        [Tooltip("Au-dessus de la table : hauteur maximale (m). Entre les deux, la bulle se met juste au-dessus de la tête du guide vue du casque, au début de la réplique, puis ne bouge plus.")]
        [SerializeField, Range(0.2f, 1.5f)] float m_AboveTableMax = 1.15f;
        [Tooltip("À côté : hauteur du centre de la bulle, en fraction de la taille du guide (0,8 ≈ le visage).")]
        [SerializeField, Range(0.3f, 1.1f)] float m_FaceHeight = 0.75f;
        [Tooltip("À côté : écart horizontal entre l'axe du guide et le bord de la bulle (m).")]
        [SerializeField, Range(0f, 1.2f)] float m_SideGap = 0.85f;
        [Tooltip("Largeur de la bulle dans la scène (m).")]
        [SerializeField, Range(0.15f, 1.5f)] float m_Width = 0.62f;
        [Tooltip("Hauteur au-dessus du haut du guide (m), bas de la queue de la bulle.")]
        [SerializeField, Range(0f, 0.5f)] float m_AboveHead = 0.10f;
        [Tooltip("Nombre de caractères au plus par page de texte ; au-delà la réplique défile en plusieurs pages.")]
        [SerializeField, Range(40, 300)] int m_MaxChars = 170;
        [Tooltip("Avance du texte sur la voix (fraction d'une page) : l'œil ne doit jamais être en retard sur l'oreille.")]
        [SerializeField, Range(0f, 0.5f)] float m_Lead = 0.15f;
        [Tooltip("Durée du fondu d'apparition / d'effacement (s).")]
        [SerializeField, Range(0f, 1f)] float m_FadeSeconds = 0.25f;
        [Tooltip("Tourner la bulle vers le casque (autour de la verticale seulement). Sinon elle garde l'orientation du guide.")]
        [SerializeField] bool m_FaceViewer = true;
        [Tooltip("Avance de la bulle vers le casque (m) : elle passe devant le guide, jamais cachée par sa tête ou son bras.")]
        [SerializeField, Range(0f, 0.8f)] float m_TowardViewer = 0.12f;
        [Tooltip("Garder la bulle affichée tant que la réplique n'est pas finie, même texte entièrement apparu.")]
        [SerializeField, Range(0f, 3f)] float m_HoldAfter = 0.4f;

        UIDocument m_Document;
        VisualElement m_Root, m_Box, m_Tail;
        Label m_Label, m_Name;
        string m_NameText = "";
        float m_Side;
        Quaternion m_TableFacing;    // côté de la table et hauteur, choisis une fois au début de la réplique
        float m_TableHeight;
        bool m_TablePoseSet;
        bool m_VoiceOnly;    // guide sans aucun rendu : la bulle est à la place de l'ancrage
        Transform m_Guide;
        GuideCaption m_Caption;
        float m_Alpha, m_Goal, m_LocalTop = -1f;
        int m_Page = -2, m_Visible = -1;

        /// <summary>Largeur des pages en pixels du panneau (le panneau est mis à l'échelle de <see cref="m_Width"/>).</summary>
        const float PanelWidth = 1100f, PanelHeight = 560f;

        public int MaxChars => m_MaxChars;

        /// <summary>Centre de la table (plateau) : la bulle « à côté » se met du côté du guide qui donne vers elle.</summary>
        public Transform TableCenter { get; set; }
        public float HoldAfter => m_HoldAfter;

        void Awake() => Init();

        void Init()
        {
            if (m_Document != null) return;
            m_Document = GetComponent<UIDocument>();
            m_Document.worldSpaceSizeMode = UIDocument.WorldSpaceSizeMode.Fixed;
            m_Document.worldSpaceSize = new Vector2(PanelWidth, PanelHeight);
            MRThemes.ApplyCurrent(gameObject);
            Build();
        }

        void OnEnable()
        {
            // Un UIDocument réactivé recrée son arbre visuel.
            if (m_Document != null) Build();
        }

        void Build()
        {
            m_Root = m_Document.rootVisualElement;
            if (m_Root == null) return;
            m_Root.Clear();
            m_Root.pickingMode = PickingMode.Ignore;
            m_Root.style.justifyContent = Justify.FlexEnd;
            m_Root.style.alignItems = Align.Center;
            m_Box = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Box.AddToClassList("mr-bubble");
            m_Name = new Label(m_NameText) { pickingMode = PickingMode.Ignore };
            m_Name.AddToClassList("mr-bubble__name");
            m_Name.style.display = string.IsNullOrEmpty(m_NameText) ? DisplayStyle.None : DisplayStyle.Flex;
            m_Box.Add(m_Name);
            m_Label = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
            m_Label.AddToClassList("mr-bubble__text");
            m_Box.Add(m_Label);
            m_Tail = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Tail.AddToClassList("mr-bubble__tail");
            m_Box.Add(m_Tail);
            m_Side = float.NaN;   // arbre neuf : la pointe et l alignement seront reposés au prochain placement
            m_Root.Add(m_Box);
            m_Root.style.opacity = m_Alpha;
            m_Page = -2;
        }

        /// <summary>Accroche la bulle au guide (son ancrage) : elle se place au-dessus de lui.</summary>
        public void Follow(Transform guide)
        {
            Init();
            if (guide != m_Guide) m_TablePoseSet = false;
            m_Guide = guide;
            m_LocalTop = -1f;
        }

        /// <summary>Nouvelle réplique (texte déjà traduit) ; null ou vide : la bulle s'efface.</summary>
        public void Say(string text) => Say(text, null);

        /// <summary>Nouvelle réplique, avec le nom de qui parle en tête de bulle (vide : pas de nom).</summary>
        public void Say(string text, string speakerName)
        {
            Init();
            m_NameText = speakerName ?? "";
            if (m_Name != null)
            {
                m_Name.text = m_NameText;
                m_Name.style.display = string.IsNullOrEmpty(m_NameText) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            m_Caption = string.IsNullOrWhiteSpace(text) ? null : new GuideCaption(text, m_MaxChars);
            m_Page = -2;
            m_Visible = -1;
            m_Goal = m_Caption == null || m_Caption.IsEmpty ? 0f : 1f;
            if (m_Alpha <= 0f) m_TablePoseSet = false;   // bulle neuve : on regarde où est le casque
            if (m_Goal > 0f) Show(0f);
        }

        /// <summary>Durée estimée de la réplique sans voix (s).</summary>
        public float SilentSeconds => m_Caption?.SilentSeconds ?? 0f;

        /// <summary>Texte à la fraction <paramref name="progress"/> de la réplique (0..1).</summary>
        public void Show(float progress)
        {
            if (m_Caption == null || m_Caption.IsEmpty || m_Label == null) return;
            var (page, visible) = m_Caption.At(progress, m_Lead);
            if (page == m_Page && visible == m_Visible) return;
            m_Page = page;
            m_Visible = visible;
            var text = m_Caption.Pages[page];
            // Le reste de la page est déjà là, transparent : la bulle garde sa taille et les lignes ne sautent pas.
            var shown = Evaveo.MRKit.Core.Modules.TextSources.Current.IsRtl ? text : text.Substring(0, visible);
            var hidden = Evaveo.MRKit.Core.Modules.TextSources.Current.IsRtl ? "" : text.Substring(visible);
            m_Label.text = Escape(shown) + (hidden.Length > 0 ? "<alpha=#00>" + Escape(hidden) : "");
        }

        /// <summary>Réplique finie ou coupée : la bulle s'efface.</summary>
        public void Hide()
        {
            m_Goal = 0f;
            m_Caption = null;
        }

        static string Escape(string s) => s.Replace("<", "<noparse><</noparse>");

        void LateUpdate()
        {
            if (m_Alpha != m_Goal)
            {
                m_Alpha = m_FadeSeconds <= 0f ? m_Goal : Mathf.MoveTowards(m_Alpha, m_Goal, Time.deltaTime / m_FadeSeconds);
                if (m_Root != null) m_Root.style.opacity = m_Alpha;
            }
            if (m_Alpha <= 0f || m_Guide == null) return;
            Place();
        }

        void Place()
        {
            if (m_LocalTop < 0f) m_LocalTop = TopOf(m_Guide, out m_VoiceOnly);
            var scale = m_Width / (PanelWidth / 100f);   // 100 px par unité (MRPanelSettings)
            transform.localScale = Vector3.one * scale;
            var height = PanelHeight / 100f * scale;
            if (m_VoiceOnly)
            {
                transform.SetPositionAndRotation(m_Guide.position, m_Guide.rotation);
                SetTailSide(0f);
                if (m_Tail != null) m_Tail.style.display = DisplayStyle.None;   // personne à désigner
                return;
            }
            if (m_Placement == Placement.AboveTable && TableCenter != null)
            {
                if (!m_TablePoseSet)
                {
                    var head = Camera.main != null ? Camera.main.transform.position : (Vector3?)null;
                    m_TableFacing = SideFacing(TableCenter, head);
                    m_TableHeight = HeightOver(TableCenter.position, m_Guide.position + Vector3.up * m_LocalTop, head, m_AboveTable, m_AboveTableMax);
                    m_TablePoseSet = true;
                }
                transform.SetPositionAndRotation(TableCenter.position + Vector3.up * (m_TableHeight + height * 0.5f), m_TableFacing);
                SetTailSide(0f);
                if (m_Tail != null) m_Tail.style.display = DisplayStyle.None;   // le nom en tête de bulle dit qui parle
                return;
            }
            if (m_Tail != null) m_Tail.style.display = StyleKeyword.Null;
            var cam = Camera.main;
            if (m_Placement == Placement.Beside)
            {
                // Côté vu du casque : droite ou gauche du guide, celui qui va vers la table (sinon la droite).
                var right = cam != null ? Flat(cam.transform.right) : Flat(m_Guide.right);
                var side = 1f;
                if (TableCenter != null && Vector3.Dot(right, Flat(TableCenter.position - m_Guide.position)) < 0f) side = -1f;
                var center = m_Guide.position + Vector3.up * (m_LocalTop * m_FaceHeight);
                transform.position = center + right * (side * (m_SideGap + m_Width * 0.5f));
                SetTailSide(-side);   // la pointe va vers le guide
            }
            else
            {
                var bottom = m_Guide.position + Vector3.up * (m_LocalTop + m_AboveHead);
                transform.position = bottom + Vector3.up * (height * 0.5f);
                SetTailSide(0f);
            }
            if (cam != null && m_TowardViewer > 0f)
            {
                // À plat : la bulle s'avance vers le casque sans descendre sur la tête du guide.
                var toCam = cam.transform.position - transform.position;
                toCam.y = 0f;
                var dist = toCam.magnitude;
                if (dist > 0.3f) transform.position += toCam / dist * Mathf.Min(m_TowardViewer, dist - 0.3f);
            }
            if (m_FaceViewer && cam != null)
            {
                var d = transform.position - cam.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            else transform.rotation = Quaternion.LookRotation(-m_Guide.forward, Vector3.up);
        }

        /// <summary>
        /// Orientation d'un panneau posé au milieu de la table, face au côté du plateau (un des quatre) le plus proche du
        /// casque ; sans casque, le côté avant (-Z du plateau).
        /// </summary>
        internal static Quaternion SideFacing(Transform table, Vector3? head)
        {
            var front = table.forward;
            front.y = 0f;
            front = front.sqrMagnitude > 1e-6f ? front.normalized : Vector3.forward;
            var away = head.HasValue ? table.position - head.Value : front;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-6f) return Quaternion.LookRotation(front, Vector3.up);
            var quarter = Mathf.Round(Vector3.SignedAngle(front, away, Vector3.up) / 90f) * 90f;
            return Quaternion.AngleAxis(quarter, Vector3.up) * Quaternion.LookRotation(front, Vector3.up);
        }

        /// <summary>
        /// Hauteur du bas de la bulle au-dessus de la table : juste au-dessus du haut du guide vu du casque, pour ne pas lui
        /// cacher le visage, entre <paramref name="min"/> et <paramref name="max"/>.
        /// </summary>
        internal static float HeightOver(Vector3 table, Vector3 guideTop, Vector3? head, float min, float max)
        {
            if (!head.HasValue) return min;
            var h = head.Value;
            var toTable = new Vector2(table.x - h.x, table.z - h.z).magnitude;
            var toGuide = new Vector2(guideTop.x - h.x, guideTop.z - h.z).magnitude;
            if (toGuide <= toTable) return min;   // le guide est devant la bulle : elle ne le cache pas
            return Mathf.Clamp(Mathf.Lerp(h.y, guideTop.y, toTable / toGuide) - table.y + 0.02f, min, Mathf.Max(min, max));
        }

        // Pointe en bas au centre (0), ou sur le côté gauche (-1) / droit (+1) de la bulle, vers le guide.
        void SetTailSide(float side)
        {
            if (m_Tail == null || Mathf.Approximately(side, m_Side)) return;
            m_Side = side;
            m_Tail.EnableInClassList("mr-bubble__tail--left", side < 0f);
            m_Tail.EnableInClassList("mr-bubble__tail--right", side > 0f);
            m_Root.style.alignItems = side < 0f ? Align.FlexStart : side > 0f ? Align.FlexEnd : Align.Center;
            m_Root.style.justifyContent = side == 0f ? Justify.FlexEnd : Justify.Center;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.right;
        }

        // Haut du guide au-dessus de son ancrage (m), d'après ses rendus ; la bulle elle-même n'en fait pas partie.
        float TopOf(Transform guide, out bool voiceOnly)
        {
            var found = false;
            var top = 0f;
            foreach (var r in guide.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || r.transform.IsChildOf(transform)) continue;
                var y = r.bounds.max.y - guide.position.y;
                top = found ? Mathf.Max(top, y) : y;
                found = true;
            }
            // Inactif compris : un personnage caché n'est pas une voix seule.
            voiceOnly = !found && guide.GetComponentInChildren<Renderer>(true) == null;
            return found ? Mathf.Max(0f, top) : 0.3f;
        }
    }
}
