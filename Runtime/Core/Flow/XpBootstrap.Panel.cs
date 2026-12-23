using UnityEngine;
using UnityEngine.UIElements;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// XpBootstrap, panneau d'accueil : placement, liaison et rafraîchissement de l'UI. Les sorties des étapes
    /// (table introuvable, colocalisation ratée…) passent par la barre d'état ; le panneau garde le menu de partie, le
    /// pincement des coins et, sur l'hôte, le panneau d'administration.
    /// </summary>
    public sealed partial class XpBootstrap
    {
        // ---------------------------------------------------------------------------- panel

        /// <summary>The content step is reached (or the start-up is over).</summary>
        bool Running => m_Pipeline != null && (m_Pipeline.Finished || m_Pipeline.Current?.Id == "content");

        string CurrentStepId => m_Pipeline?.Current?.Id;

        bool NeedsCorners => m_Coloc != null && m_Coloc.NeedsCorners;

        bool NeedsHeight => m_Height != null && m_Height.Needed &&
                            (Running || CurrentStepId == StartupStepIds.Table);

        void UpdatePanel()
        {
            if (m_WelcomePanel == null)
                return;

            var running = Running;
            var role = m_Context.Role;
            var admin = running && role == NetRole.Host && m_Definition.AdminPanel != null;
            // A participant that lost the host's table while running sees why its board is gone.
            var welcome = !running || NeedsCorners || NeedsHeight;

            var active = admin || welcome;
            // One start-up panel: the welcome panel shows the step and its exits, the status bar waits (browser:
            // the welcome panel is docked hidden, the bar stays).
            if (m_StatusBar != null)
                m_StatusBar.Muted = welcome && !Evaveo.MRKit.Desktop.DesktopMode.FlatScreen;
            if (m_WelcomePanel.gameObject.activeSelf != active)
            {
                m_WelcomePanel.gameObject.SetActive(active);
                m_Bound = null;
            }
            if (!active)
                return;

            if (admin != m_ShowingAdmin)
            {
                m_ShowingAdmin = admin;
                m_WelcomePanel.visualTreeAsset = admin ? m_Definition.AdminPanel : m_WelcomeTree;
                m_Bound = null;
            }

            // Bind once the tree is built, and again after every rebuild (layout swap, re-enable).
            var root = m_WelcomePanel.rootVisualElement;
            if (root == null || root.childCount == 0)
                return;
            if (root[0] != m_Bound)
            {
                m_Bound = root[0];
                if (admin)
                    m_Context.SetAdminPanel(root);
                else
                    BindWelcome(root);
            }

            if (!admin)
            {
                RefreshWelcome(root);
                PlaceWelcome();
            }
        }

        /// <summary>
        /// The welcome panel goes above the board (scanned table, or in front) or, before any board, in front of the
        /// player; again each time the board's placement changes, until the user grabs it.
        /// </summary>
        void PlaceWelcome()
        {
            if (!m_PlaceWelcome)
                return;
            // Above the board wherever it is (scanned table, or in front); in front of the head only before any board.
            var board = m_Anchor?.Anchor;
            var source = board != null ? m_Surface?.Surface : null;
            if (source == m_WelcomePlacedOn)
                return;
            var camera = Evaveo.MRKit.UI.MRButtonPanel.ResolveCamera();
            if (camera == null)
                return;
            var head = camera.transform;
            if (head.position.sqrMagnitude < 1e-4f && Quaternion.Angle(head.rotation, Quaternion.identity) < 0.5f)
                return;   // Head not tracked yet.
            var panel = Evaveo.MRKit.UI.MRGrabbablePanel.RootOf(m_WelcomePanel);
            if (panel.TryGetComponent<Evaveo.MRKit.UI.MRGrabbablePanel>(out var grabbable) && grabbable.Moved)
                return;
            m_WelcomePlacedOn = source;

            Vector3 position;
            Quaternion rotation;
            if (source != null)
            {
                position = board.position + Vector3.up * m_WelcomeLift;
                var facing = Vector3.ProjectOnPlane(position - head.position, Vector3.up);
                rotation = Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing : head.forward, Vector3.up);
            }
            else
            {
                Evaveo.MRKit.UI.MRPanelPlacement.Pose(head.position, head.forward, m_WelcomeDistance, 0f, m_WelcomeEyeOffset,
                    out position, out rotation);
            }
            panel.SetPositionAndRotation(position, rotation);
        }

        void BindWelcome(VisualElement root)
        {
            Bind(root, "corners-restart", null, () =>
            {
                if (NeedsHeight) m_Height.Skip();
                else m_Coloc?.RestartCorners();
            });
            if (root.Q<Label>("title") is { } title)
                title.text = m_Definition.DisplayName;
        }

        static void Bind(VisualElement root, string name, string label, System.Action click)
        {
            var button = root.Q<Button>(name);
            if (button == null)
                return;
            if (label != null)
                button.text = label;
            button.clicked += click;
        }

        void RefreshWelcome(VisualElement root)
        {
            if (root.Q<Label>("step") is { } step)
                step.text = Message();
            Text(root, "corners-restart", NeedsHeight ? "kit.height.skip" : "kit.corners.restart");
            var direction = TextSources.Current.IsRtl ? LanguageDirection.RTL : LanguageDirection.LTR;
            if (root.languageDirection != direction)
                root.languageDirection = direction;
            var atRole = CurrentStepId == StartupStepIds.Role;
            var choice = TextSources.Current as ILanguageChoice;
            var askLanguage = atRole && m_ChooseLanguage && !m_LanguageChosen && choice != null && choice.CanChoose;
            BuildLanguages(root, choice, askLanguage);
            Show(root, "languages", askLanguage);
            BuildParty(root, atRole && !askLanguage);
            Show(root, "roles", atRole && !askLanguage);
            RefreshExits(root);
            Show(root, "corner-actions", NeedsCorners || NeedsHeight);
        }

        bool m_LanguageChosen;
        bool m_LanguagesBuilt;

        // Langues : un bouton par langue offerte, son nom écrit dans sa langue ; le choix fait apparaître les rôles.
        void BuildLanguages(VisualElement root, ILanguageChoice choice, bool show)
        {
            var row = root.Q<VisualElement>("languages");
            if (row == null)
            {
                if (show) m_LanguageChosen = true;   // panneau sans rangée de langues : rôles directement
                return;
            }
            if (!show || (m_LanguagesBuilt && row.childCount > 0)) return;
            m_LanguagesBuilt = true;
            row.Clear();
            foreach (var code in choice.Languages)
            {
                var c = code;
                var button = new Button(() => { choice.Choose(c); m_LanguageChosen = true; m_Pipeline?.Relabel(); }) { text = choice.NativeName(c) };
                button.AddToClassList("mr-button");
                button.style.unityTextGenerator = TextGeneratorType.Advanced;
                row.Add(button);
            }
        }

        VisualElement m_PartyRow;     // La rangée remplie, et ce qu'elle montre : refaite seulement quand ses boutons changent.
        string m_PartyShown;
        readonly System.Collections.Generic.List<(Button button, System.Func<string> text)> m_PartyButtons = new();

        const int k_MaxPartiesShown = 4;

        /// <summary>Couleur des parties, dans l'ordre de <see cref="PartyTexts.Table"/> : bleue, rouge, verte, jaune, violette, orange.</summary>
        static readonly (Color back, Color text)[] k_PartyColors =
        {
            (new Color(0.16f, 0.44f, 0.86f), Color.white),
            (new Color(0.80f, 0.20f, 0.20f), Color.white),
            (new Color(0.13f, 0.54f, 0.27f), Color.white),
            (new Color(0.96f, 0.79f, 0.20f), new Color(0.12f, 0.10f, 0.02f)),
            (new Color(0.50f, 0.27f, 0.75f), Color.white),
            (new Color(0.95f, 0.55f, 0.15f), new Color(0.14f, 0.07f, 0.01f)),
        };

        /// <summary>
        /// Menu de partie, dans la rangée « roles » du panneau (ses boutons d'origine, présentateur et participant, sont
        /// retirés : une XP publiée avant ce menu garde son ancien panneau). Une touche 3D perd l'appui en cours quand son
        /// bouton est refait : les nombres qui bougent vont dans le texte du panneau, pas ici.
        /// </summary>
        void BuildParty(VisualElement root, bool show)
        {
            var row = root.Q<VisualElement>("roles");
            if (row == null || !show || m_Party == null)
                return;
            var parties = m_Party.Parties;
            var shown = new System.Text.StringBuilder().Append(m_Party.Screen).Append(m_Party.Online).Append(m_Party.CanGuide);
            if (m_Party.Screen == PartyScreen.Choose)
                for (var i = 0; i < parties.Count && i < k_MaxPartiesShown; i++)
                    shown.Append('|').Append(parties[i].Id);
            var signature = shown.ToString();
            if (row != m_PartyRow || signature != m_PartyShown)
            {
                m_PartyRow = row;
                m_PartyShown = signature;
                m_PartyButtons.Clear();
                row.Clear();
                row.style.flexDirection = FlexDirection.Column;
                row.style.alignItems = Align.Stretch;
                FillParty(row, parties);
            }
            foreach (var (button, text) in m_PartyButtons)
            {
                var label = text();
                if (button.text != label) button.text = label;
            }
        }

        void FillParty(VisualElement row, System.Collections.Generic.IReadOnlyList<PartyOffer> parties)
        {
            switch (m_Party.Screen)
            {
                case PartyScreen.Choose:
                    var count = m_Party.Online ? Mathf.Min(parties.Count, k_MaxPartiesShown) : 0;
                    for (var i = 0; i < count; i++)
                    {
                        var party = parties[i];
                        var join = PartyButton(row, () => string.Format(PartyTexts.Get("kit.party.join"), PartyTexts.Table(party.Color)),
                            () => m_Party.Join(party.Id), false);
                        var (back, text) = k_PartyColors[(party.Color % k_PartyColors.Length + k_PartyColors.Length) % k_PartyColors.Length];
                        join.style.backgroundColor = back;
                        join.style.color = text;
                    }
                    if (m_Party.Online)
                        PartyButton(row, () => PartyTexts.Get(count > 0 ? "kit.party.new" : "kit.party.create"), () => m_Party.Create(), count == 0);
                    PartyButton(row, () => PartyTexts.Get("kit.party.solo"), () => m_Party.Solo(), !m_Party.Online);
                    break;
                case PartyScreen.Joining:
                    PartyButton(row, () => PartyTexts.Get("kit.party.cancel"), () => m_Party.Cancel(), false);
                    break;
                case PartyScreen.Lobby:
                    PartyButton(row, () => L("kit.start"), () => m_Party.Launch(), true);
                    if (m_Party.CanGuide)
                        PartyButton(row, () => PartyTexts.Get(m_Party.Guide ? "kit.party.guide.on" : "kit.party.guide.off"),
                            () => m_Party.Guide = !m_Party.Guide, false);
                    PartyButton(row, () => PartyTexts.Get("kit.party.cancel"), () => m_Party.Cancel(), false);
                    break;
            }
        }

        Button PartyButton(VisualElement row, System.Func<string> text, System.Action click, bool primary)
        {
            var button = new Button(click) { text = text() };
            button.AddToClassList("mr-button");
            if (primary) button.AddToClassList("mr-button--primary");
            button.style.unityTextGenerator = TextGeneratorType.Advanced;
            button.style.marginRight = 0;
            button.style.marginBottom = 16;
            row.Add(button);
            m_PartyButtons.Add((button, text));
            return button;
        }

        /// <summary>Le texte du menu de partie : ce qui se passe, et combien de casques sont là.</summary>
        string PartyMessage()
        {
            string Count(PartyOffer p) => string.Format(PartyTexts.Get("kit.party.count"), p.Headsets);
            string Table(PartyOffer p)
            {
                var name = PartyTexts.Table(p.Color);
                return name.Length > 0 ? char.ToUpper(name[0]) + name.Substring(1) : name;
            }

            switch (m_Party.Screen)
            {
                case PartyScreen.Joining:
                    return string.Format(PartyTexts.Get("kit.party.joining"), PartyTexts.Table(m_Party.Current.Color));
                case PartyScreen.Lobby:
                    return $"{Table(m_Party.Current)} · {Count(m_Party.Current)}\n{PartyTexts.Get("kit.party.lobby")}";
            }
            if (!m_Party.Online)
                return PartyTexts.Get("kit.party.offline");
            if (m_Party.Problem != null)
                return PartyTexts.Get(m_Party.Problem);
            var lines = new System.Text.StringBuilder(PartyTexts.Get("kit.party.ask"));
            var parties = m_Party.Parties;
            for (var i = 0; i < parties.Count && i < k_MaxPartiesShown; i++)
            {
                lines.Append('\n').Append(Table(parties[i])).Append(" · ").Append(Count(parties[i]));
                if (parties[i].Started) lines.Append(" · ").Append(PartyTexts.Get("kit.party.started"));
            }
            return lines.ToString();
        }

        string m_ExitsShown;   // Exits last drawn on the welcome panel (ids), to rebuild only on change.

        /// <summary>
        /// The current step's exits (Retry, Go on alone, Place in front…) as buttons of the welcome panel: one panel
        /// during start-up, themed by the sheet. The status bar keeps quiet while this panel is up.
        /// </summary>
        void RefreshExits(VisualElement root)
        {
            var row = root.Q("step-exits");
            if (row == null || m_Status == null)
                return;
            var exits = m_Status.Exits;
            var signature = string.Join("|", System.Linq.Enumerable.Select(exits, e => e.Id + "=" + e.Label));
            if (signature == m_ExitsShown && row.childCount == exits.Count)
                return;
            m_ExitsShown = signature;
            row.Clear();
            for (var i = 0; i < exits.Count; i++)
            {
                var id = exits[i].Id;
                var button = new Button(() => m_Status?.Choose(id)) { text = exits[i].Label };
                button.AddToClassList("mr-button");
                if (i == 0)
                    button.AddToClassList("mr-button--primary");
                row.Add(button);
            }
            row.style.display = exits.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        static string L(string key) => TextSources.Current.Get(k_KitTable, key, key);

        static void Text(VisualElement root, string name, string key)
        {
            if (root.Q<TextElement>(name) is { } e)
                e.text = L(key);
        }

        static void Show(VisualElement root, string name, bool visible)
        {
            var element = root.Q(name);
            if (element != null)
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The step's own text; the corner pinch (colocalisation, or running) has its own messages.</summary>
        string Message()
        {
            var id = CurrentStepId;
            if (NeedsHeight)
                return L(m_Height.Progress > 0.15f ? "kit.height.hold" : "kit.height.hand");
            if (Running || id == "coloc")
                return CornerMessage();
            if (id == StartupStepIds.Role && m_ChooseLanguage && !m_LanguageChosen
                && TextSources.Current is ILanguageChoice { CanChoose: true })
                return L("kit.welcome.language");
            // Partie à choisir : la consigne dans la langue choisie (le texte de l'étape a été écrit avant le choix).
            if (id == StartupStepIds.Role && m_Pipeline != null && m_Pipeline.CurrentState == StepState.Running)
                return m_Party != null ? PartyMessage() : L("kit.welcome.role");
            return m_Pipeline != null ? m_Pipeline.StatusText : string.Empty;
        }

        string CornerMessage()
        {
            if (!NeedsCorners)
                return L("anchor.look");
            if (m_Coloc.Picked != 0)
                return L("kit.corners.second");
            return PartyTexts.Get(m_Context.Role == NetRole.Host ? "kit.corners.first.create" : "kit.corners.first.join");
        }
    }
}
