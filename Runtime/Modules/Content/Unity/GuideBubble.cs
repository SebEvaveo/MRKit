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
    /// place ou une taille propre à ce guide. Un guide sans personnage (voix seule) : au-dessus de la table aussi, ou à la
    /// place de son ancrage (<see cref="m_VoiceAtAnchor"/>).
    /// <para>
    /// Quand c'est au visiteur de jouer, la même bulle porte la consigne et les réponses à toucher (<see cref="SetPrompt"/>,
    /// rempli par <see cref="ContentPromptView"/>) : on répond là où on regarde. Ses boutons sont touchés au doigt et au
    /// rayon par la <see cref="MRKeyLayer"/> du prefab (boutons plats).
    /// </para>
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class GuideBubble : MonoBehaviour
    {
        public enum Placement { Beside, AboveHead, AboveTable }

        [Tooltip("À côté : à hauteur du visage, du côté de la table vu du casque (on la voit tout de suite). Au-dessus : au-dessus de la tête. Au-dessus de la table : fixe au milieu du plateau, sans jamais pivoter avec la tête (en réalité mixte, un panneau qui suit le regard gêne).")]
        [SerializeField] Placement m_Placement = Placement.AboveTable;
        [Tooltip("Au-dessus de la table : hauteur du bas de la bulle au-dessus du plateau (m) pendant une voix, pour ne pas cacher la maquette. Un visiteur dont les yeux sont plus bas (assis, enfant) l'a plus bas.")]
        [SerializeField, Range(0.2f, 1.5f)] float m_AboveTable = 0.7f;
        [Tooltip("Au-dessus de la table : hauteur maximale (m). Entre les deux, la bulle se met juste au-dessus de la tête du guide vue du casque, au début de la réplique, puis ne bouge plus.")]
        [SerializeField, Range(0.2f, 1.5f)] float m_AboveTableMax = 1.15f;
        [Tooltip("Réponses à toucher : la bulle entière est centrée à cette hauteur sous les yeux du visiteur (m).")]
        [SerializeField, Range(0f, 0.4f)] float m_BelowEyes = 0.05f;
        [Tooltip("La bulle calée sur les yeux ne descend jamais plus bas que cette hauteur au-dessus du plateau (m).")]
        [SerializeField, Range(0.05f, 1f)] float m_EyesFloor = 0.3f;
        [Tooltip("Durée du glissement vers la nouvelle hauteur quand des réponses arrivent ou s'en vont (s).")]
        [SerializeField, Range(0f, 1f)] float m_SlideSeconds = 0.35f;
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
        [Tooltip("Voix sans personnage : garder la bulle à la place de son ancrage (ex. près de la barre). Décoché : au-dessus de la table comme les autres, on lit sans baisser la tête.")]
        [SerializeField] bool m_VoiceAtAnchor;
        [Tooltip("Garder la bulle affichée tant que la réplique n'est pas finie, même texte entièrement apparu.")]
        [SerializeField, Range(0f, 3f)] float m_HoldAfter = 0.4f;

        UIDocument m_Document;
        VisualElement m_Root, m_Box, m_Tail;
        Label m_Label, m_Name;
        string m_NameText = "";
        float m_Side;
        Quaternion m_TableFacing;    // côté de la table et hauteur, choisis une fois au début de la réplique
        float m_TableHeight, m_TableGoal, m_SlideFrom, m_SlideAt = -1f;
        bool m_TablePoseSet;
        int m_MeasureAt = -1;        // image où la bulle aura sa nouvelle taille : hauteur à recalculer
        bool m_VoiceOnly;    // guide sans aucun rendu : la bulle est à la place de l'ancrage
        Transform m_Guide;
        GuideCaption m_Caption;
        float m_Alpha, m_Goal, m_LocalTop = -1f;
        int m_Page = -2, m_Visible = -1;

        /// <summary>Largeur des pages en pixels du panneau (le panneau est mis à l'échelle de <see cref="m_Width"/>).</summary>
        const float PanelWidth = 1100f, PanelHeight = 900f;
        /// <summary>Hauteur pour laquelle les ancrages des voix sans personnage ont été posés à la main.</summary>
        const float AuthoredHeight = 560f;
        /// <summary>Écart (m) entre l'axe du regard vers un guide et le centre de la table, au-delà duquel la bulle ne le cache pas.</summary>
        const float SideClear = 0.55f;
        /// <summary>Le visiteur a changé de côté (degrés, secondes) : la bulle s'efface et revient face à lui, sans pivoter.</summary>
        const float TurnedAway = 65f, TurnedSeconds = 1f;
        /// <summary>Le visiteur s'est levé ou assis (m, secondes) : la bulle glisse à sa nouvelle hauteur. Se pencher un instant ne compte pas.</summary>
        const float StoodUp = 0.2f, StoodSeconds = 1.5f;
        /// <summary>Un objet de la maquette passe devant la bulle : elle monte au-dessus de lui, au plus à cette hauteur (m) au-dessus des yeux.</summary>
        const float MaxOverEyes = 0.2f;
        /// <summary>Tailles (m) des objets qui comptent : ni poussières ni décor (ciel, personnages) ; intervalle de contrôle (s).</summary>
        const float SmallestHiding = 0.05f, LargestHiding = 0.9f, HidingEvery = 1f;

        VisualElement m_Choices;
        Button m_Skip;
        string m_Prompt;
        string[] m_ChoiceTexts = System.Array.Empty<string>();
        string m_ChoicesBuilt;
        bool m_CanSkip, m_Moving, m_PanelBelow;
        static readonly System.Collections.Generic.List<Renderer> s_Renderers = new System.Collections.Generic.List<Renderer>();
        float m_NextHidingCheck;
        float m_AwaySince = -1f, m_StoodSince = -1f, m_EyesAt;

        /// <summary>Une réponse de la bulle a été touchée (index dans <see cref="SetPrompt"/>).</summary>
        public event System.Action<int> ChoiceClicked;
        /// <summary>Le texte de la bulle a été touché pendant une réplique.</summary>
        public event System.Action Skipped;

        public int MaxChars => m_MaxChars;

        /// <summary>Un panneau (quiz) est ouvert au-dessus du plateau : la bulle reste au-dessus de lui.</summary>
        public bool PanelBelow
        {
            get => m_PanelBelow;
            set
            {
                if (m_PanelBelow == value) return;
                m_PanelBelow = value;
                m_MeasureAt = Time.frameCount + 2;
            }
        }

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
            // « panel » : la carte que MRKeyLayer prend pour la profondeur du panneau.
            m_Box = new VisualElement { name = "panel", pickingMode = PickingMode.Ignore };
            m_Box.AddToClassList("mr-bubble");
            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.AddToClassList("mr-bubble__body");
            m_Name = new Label(m_NameText) { pickingMode = PickingMode.Ignore };
            m_Name.AddToClassList("mr-bubble__name");
            m_Name.style.display = string.IsNullOrEmpty(m_NameText) ? DisplayStyle.None : DisplayStyle.Flex;
            body.Add(m_Name);
            m_Label = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
            m_Label.AddToClassList("mr-bubble__text");
            body.Add(m_Label);
            // Toucher le texte passe la fin de la réplique : une zone sur tout le texte, son signe dans le coin.
            m_Skip = new Button(() => { if (m_CanSkip && m_Goal > 0f) Skipped?.Invoke(); }) { text = "»" };
            m_Skip.AddToClassList("mr-bubble__skip");
            body.Add(m_Skip);
            m_Box.Add(body);
            m_Choices = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Choices.AddToClassList("mr-bubble__choices");
            m_Box.Add(m_Choices);
            m_ChoicesBuilt = null;
            ShowSkip();
            m_Tail = new VisualElement { pickingMode = PickingMode.Ignore };
            m_Tail.AddToClassList("mr-bubble__tail");
            m_Box.Add(m_Tail);
            m_Side = float.NaN;   // arbre neuf : la pointe et l alignement seront reposés au prochain placement
            m_Root.Add(m_Box);
            m_Root.style.opacity = m_Alpha;
            m_Root.style.visibility = m_Alpha > 0f ? Visibility.Visible : Visibility.Hidden;
            m_Page = -2;
            Apply();
        }

        bool Speaking => m_Caption != null && !m_Caption.IsEmpty;

        /// <summary>La réplique en cours peut être passée : le texte de la bulle devient une zone à toucher.</summary>
        public bool CanSkip
        {
            get => m_CanSkip;
            set
            {
                if (m_CanSkip == value) return;
                m_CanSkip = value;
                ShowSkip();
            }
        }

        void ShowSkip()
        {
            if (m_Skip != null) m_Skip.style.display = m_CanSkip ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// À au visiteur de jouer : consigne (montrée quand aucun guide n'écrit dans la bulle) et réponses à toucher, sous le
        /// texte. Null et vide : plus rien à proposer, la bulle suit les guides seuls.
        /// </summary>
        public void SetPrompt(string text, System.Collections.Generic.IReadOnlyList<string> choices)
        {
            Init();
            m_Prompt = string.IsNullOrWhiteSpace(text) ? null : text;
            m_ChoiceTexts = choices == null || choices.Count == 0 ? System.Array.Empty<string>() : System.Linq.Enumerable.ToArray(choices);
            Apply();
            if (m_Goal > 0f) m_MeasureAt = Time.frameCount + 2;   // UI Toolkit donne la nouvelle taille à l'image suivante
        }

        // Ce que la bulle montre maintenant. Plus rien à montrer : elle s'efface telle quelle, sans se vider d'abord.
        void Apply()
        {
            m_Goal = Speaking || m_Prompt != null || m_ChoiceTexts.Length > 0 ? 1f : 0f;
            if (m_Goal <= 0f || m_Label == null) return;
            if (m_Alpha <= 0f) m_TablePoseSet = false;   // bulle neuve : on regarde où est le casque
            if (!Speaking && (m_Prompt != null || m_Alpha <= 0f))
            {
                m_Label.text = m_Prompt != null ? Escape(m_Prompt) : "";
                m_NameText = "";
            }
            m_Name.style.display = string.IsNullOrEmpty(m_NameText) ? DisplayStyle.None : DisplayStyle.Flex;
            m_Label.style.display = !Speaking && string.IsNullOrEmpty(m_Label.text) ? DisplayStyle.None : DisplayStyle.Flex;
            var wanted = string.Join("\n", m_ChoiceTexts);
            if (wanted == m_ChoicesBuilt) return;
            m_ChoicesBuilt = wanted;
            m_Choices.Clear();
            for (var i = 0; i < m_ChoiceTexts.Length; i++)
            {
                var index = i;
                var button = new Button(() => { if (m_Goal > 0f) ChoiceClicked?.Invoke(index); }) { text = m_ChoiceTexts[i] };
                button.AddToClassList("mr-button");
                button.AddToClassList("mr-bubble__choice");
                m_Choices.Add(button);
            }
            m_Choices.style.display = m_ChoiceTexts.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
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
            m_NameText = string.IsNullOrWhiteSpace(text) ? "" : speakerName ?? "";
            if (m_Name != null) m_Name.text = m_NameText;
            m_Caption = string.IsNullOrWhiteSpace(text) ? null : new GuideCaption(text, m_MaxChars);
            m_Page = -2;
            m_Visible = -1;
            if (Speaking) Show(0f);
            Apply();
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
            m_Caption = null;
            Apply();
        }

        static string Escape(string s) => s.Replace("<", "<noparse><</noparse>");

        void LateUpdate()
        {
            var goal = m_Moving ? 0f : m_Goal;
            if (m_Alpha != goal)
            {
                m_Alpha = m_FadeSeconds <= 0f ? goal : Mathf.MoveTowards(m_Alpha, goal, Time.deltaTime / m_FadeSeconds);
                if (m_Root != null)
                {
                    m_Root.style.opacity = m_Alpha;
                    // Effacée = cachée : ses zones à toucher et sa profondeur ne restent pas devant la maquette.
                    m_Root.style.visibility = m_Alpha > 0f ? Visibility.Visible : Visibility.Hidden;
                }
            }
            if (m_Alpha <= 0f)
            {
                if (m_Moving) m_TablePoseSet = m_Moving = false;
                return;
            }
            if (m_Guide == null && TableCenter == null) return;
            Place();
        }

        // Une consigne attend longtemps : si le visiteur passe de l'autre côté de la table, la bulle le rejoint en fondu ;
        // s'il se lève ou s'assoit, elle glisse à sa hauteur.
        void WatchViewer()
        {
            var cam = Camera.main;
            if (m_Moving || cam == null) return;
            if (Mathf.Abs(cam.transform.position.y - m_EyesAt) < StoodUp) m_StoodSince = -1f;
            else if (m_StoodSince < 0f) m_StoodSince = Time.time;
            else if (Time.time - m_StoodSince >= StoodSeconds) m_MeasureAt = Time.frameCount;
            var away = Vector3.ProjectOnPlane(transform.position - cam.transform.position, Vector3.up);
            if (away.sqrMagnitude < 1e-4f || Vector3.Angle(away, m_TableFacing * Vector3.forward) < TurnedAway)
            {
                m_AwaySince = -1f;
                return;
            }
            if (m_AwaySince < 0f) m_AwaySince = Time.time;
            if (Time.time - m_AwaySince < TurnedSeconds) return;
            m_AwaySince = -1f;
            m_Moving = true;
        }

        void Place()
        {
            if (m_LocalTop < 0f && m_Guide != null) m_LocalTop = TopOf(m_Guide, out m_VoiceOnly);
            var scale = m_Width / (PanelWidth / 100f);   // 100 px par unité (MRPanelSettings)
            transform.localScale = Vector3.one * scale;
            var height = PanelHeight / 100f * scale;
            if (m_VoiceOnly && Speaking && (m_VoiceAtAnchor || TableCenter == null))
            {
                m_TablePoseSet = false;
                var lift = (PanelHeight - AuthoredHeight) * 0.5f / 100f * scale;   // le bas de la bulle reste où il a été posé
                transform.SetPositionAndRotation(m_Guide.position + m_Guide.up * lift, m_Guide.rotation);
                SetTailSide(0f);
                if (m_Tail != null) m_Tail.style.display = DisplayStyle.None;   // personne à désigner
                return;
            }
            // Une consigne n'est dite par personne, une voix sans personnage n'a pas de place : au-dessus de la table.
            if (TableCenter != null && (m_Placement == Placement.AboveTable || m_Guide == null || m_VoiceOnly || !Speaking))
            {
                if (!m_TablePoseSet)
                {
                    m_TableFacing = SideFacing(TableCenter, Head);
                    if (m_Alpha <= 0.5f)   // déjà lue (autre guide) : elle glisse à sa nouvelle hauteur, sans sauter
                    {
                        m_TableHeight = TableHeightNow(scale);
                        m_SlideAt = -1f;
                    }
                    m_MeasureAt = Time.frameCount + 2;
                    m_TablePoseSet = true;
                }
                if (m_MeasureAt >= 0 && Time.frameCount >= m_MeasureAt)
                {
                    m_MeasureAt = -1;
                    SlideTo(TableHeightNow(scale));
                }
                else if (m_Goal > 0f && Time.time >= m_NextHidingCheck)
                {
                    // Un objet grandit ou arrive après la question (planète en grand) : la bulle monte, elle ne redescend pas sous le doigt.
                    m_NextHidingCheck = Time.time + HidingEvery;
                    if (Head is { } eyes)
                    {
                        var over = OverModel(eyes, m_TableGoal, CardHeight(scale), eyes.y + MaxOverEyes - TableCenter.position.y);
                        if (over > m_TableGoal + 0.02f) SlideTo(over);
                    }
                }
                if (m_SlideAt >= 0f)
                {
                    var t = (Time.time - m_SlideAt) / m_SlideSeconds;
                    m_TableHeight = Mathf.SmoothStep(m_SlideFrom, m_TableGoal, t);
                    if (t >= 1f) m_SlideAt = -1f;
                }
                WatchViewer();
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

        static Vector3? Head => Camera.main != null ? Camera.main.transform.position : (Vector3?)null;

        void SlideTo(float height)
        {
            m_TableGoal = height;
            m_SlideFrom = m_TableHeight;
            m_SlideAt = m_Alpha > 0.5f && m_SlideSeconds > 0f ? Time.time : -1f;   // à peine visible : tout de suite à sa place
            if (m_SlideAt < 0f) m_TableHeight = height;
            m_NextHidingCheck = Time.time + HidingEvery;
        }

        // Carte en mètres ; NaN avant la première mise en page.
        float CardHeight(float scale) => m_Box != null && m_Box.layout.height > 0f ? m_Box.layout.height / 100f * scale : 0.25f;

        // Hauteur du bas de la bulle pour qu'aucun objet de la maquette ne passe devant elle.
        float OverModel(Vector3 head, float bottom, float card, float highest)
        {
            TableCenter.GetComponentsInChildren(false, s_Renderers);
            for (var pass = 0; pass < 3; pass++)   // monter peut mettre un autre objet devant
            {
                var before = bottom;
                foreach (var r in s_Renderers)
                {
                    if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                    var b = r.bounds;
                    var size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                    if (size < SmallestHiding || size > LargestHiding) continue;
                    var over = OverObject(TableCenter.position, head, b, m_Width * 0.5f, bottom, card);
                    if (over <= highest) bottom = Mathf.Max(bottom, over);   // trop haut pour passer au-dessus : tant pis, on reste à hauteur des yeux
                }
                if (bottom <= before) break;
            }
            s_Renderers.Clear();
            return bottom;
        }

        /// <summary>
        /// Hauteur du bas de la bulle (au milieu de la table, au-dessus d'elle) pour voir toute la carte par-dessus un objet ;
        /// <paramref name="bottom"/> s'il est derrière, à côté, dessous ou au-dessus.
        /// </summary>
        internal static float OverObject(Vector3 table, Vector3 head, Bounds thing, float halfWidth, float bottom, float card)
        {
            var toTable = new Vector2(table.x - head.x, table.z - head.z);
            var distance = toTable.magnitude;
            if (distance < 0.1f) return bottom;
            var dir = toTable / distance;
            var to = new Vector2(thing.center.x - head.x, thing.center.z - head.z);
            var along = Vector2.Dot(to, dir);
            var radius = Mathf.Max(thing.extents.x, thing.extents.z);
            if (along < 0.1f || along - radius > distance) return bottom;   // derrière le visiteur, ou derrière la bulle
            var k = distance / along;
            if ((Mathf.Abs(to.x * dir.y - to.y * dir.x) - radius) * k > halfWidth) return bottom;
            var top = head.y + (thing.max.y - head.y) * k - table.y;
            var low = head.y + (thing.min.y - head.y) * k - table.y;
            return top <= bottom || low >= bottom + card ? bottom : top + 0.02f;
        }

        // Hauteur du bas de la bulle, choisie une fois (nouvelle bulle, consigne ou réponses qui changent, visiteur levé ou assis), jamais suivie.
        float TableHeightNow(float scale)
        {
            var table = TableCenter.position;
            var head = Head;
            m_EyesAt = head?.y ?? 0f;
            m_StoodSince = -1f;
            var card = CardHeight(scale);
            var eyes = AtEyes(table.y, head, card, m_BelowEyes, PanelBelow ? m_AboveTable : m_EyesFloor, m_AboveTable);
            if (head.HasValue) eyes = OverModel(head.Value, eyes, card, head.Value.y + MaxOverEyes - table.y);   // jamais derrière un objet
            if (m_ChoiceTexts.Length > 0) return eyes;   // on lit et on touche : les yeux d'abord, même devant un guide
            var min = Mathf.Min(m_AboveTable, eyes);
            return m_Guide == null || m_VoiceOnly ? min
                : HeightOver(table, m_Guide.position + Vector3.up * m_LocalTop, head, min, m_AboveTableMax);
        }

        /// <summary>
        /// Hauteur du bas de la bulle au-dessus de la table pour que son milieu soit <paramref name="below"/> sous les yeux,
        /// jamais sous <paramref name="floor"/> ; sans casque, <paramref name="fallback"/>.
        /// </summary>
        internal static float AtEyes(float tableY, Vector3? head, float card, float below, float floor, float fallback) =>
            head.HasValue ? Mathf.Max(floor, head.Value.y - below - card * 0.5f - tableY) : fallback;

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
            // Guide sur le côté : la bulle ne passe pas devant lui, elle reste à hauteur des yeux.
            var aside = Mathf.Abs((guideTop.x - h.x) * (table.z - h.z) - (guideTop.z - h.z) * (table.x - h.x)) / toGuide;
            if (aside > SideClear) return min;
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
