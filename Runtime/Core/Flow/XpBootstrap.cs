using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Entry point of an XP: composes the modules listed on its sheet (<see cref="ModulesOf"/>),
    /// runs their start-up steps (<see cref="StartupPipeline"/> : permissions, table, role, colocalisation, then
    /// <see cref="ContentStep"/>) and hands over to <see cref="IXpContent"/> with an <see cref="XpContext"/> that reads
    /// the modules' services. The steps' messages and exits go to the status bar (<see cref="m_StatusBar"/>); the welcome
    /// panel keeps the role buttons, the corner pinch and, on the host, the admin panel.
    /// <para>
    /// Les réglages de table, de réseau et de colocalisation sont sur la fiche (configs des modules), plus ici.
    /// </para>
    /// </summary>
    public sealed partial class XpBootstrap : MonoBehaviour
    {
        [SerializeField, Tooltip("The XP: roles, board prefab, admin panel, colocalisation on/off.")]
        ExperienceDefinition m_Definition;

        [SerializeField, Tooltip("MonoBehaviour implementing IXpContent, started once the welcome path is done.")]
        MonoBehaviour m_Content;

        [SerializeField, Tooltip("UIDocument showing MRWelcomePanel.uxml; on the host it then shows the admin panel.")]
        UIDocument m_WelcomePanel;

        [SerializeField, Tooltip("Barre d'état du casque (PF_MRStatusBar) : messages et sorties du démarrage. Vide = pas de barre.")]
        Evaveo.MRKit.UI.MRStatusBar m_StatusBar;

        [SerializeField, Tooltip("Plateau caché tant que le visiteur n'a pas choisi son rôle (le panneau d'accueil reste seul).")]
        bool m_HideBoardUntilRole = true;

        [SerializeField, Tooltip("Proposer la langue (s'il y en a plusieurs) sur le panneau d'accueil, avant le rôle.")]
        bool m_ChooseLanguage = true;

        [SerializeField, Min(1f), Tooltip("Secondes sans fin ni échec d'une étape de démarrage avant d'en proposer les sorties.")]
        float m_StepStallSeconds = 20f;

        [SerializeField, Min(0f), Tooltip("Secondes d'attente au plus de la table de textes du Kit avant de lancer le démarrage " +
                                          "(sinon les messages s'affichent en clés brutes). Au-delà, il démarre quand même.")]
        float m_TextsTimeoutSeconds = 3f;

        [SerializeField, Tooltip("Welcome panel: put it on the scanned table (the board is not shown yet), else in front " +
                                 "of the player. Off: it stays where the scene put it.")]
        bool m_PlaceWelcome = true;

        [SerializeField, Tooltip("Welcome panel on the table: height of its centre above the table top, in metres.")]
        float m_WelcomeLift = 0.3f;

        [SerializeField, Tooltip("Welcome panel in front of the player: distance from the head, in metres.")]
        float m_WelcomeDistance = 0.7f;

        [SerializeField, Tooltip("Welcome panel in front of the player: height from the eyes, in metres (negative = lower).")]
        float m_WelcomeEyeOffset = -0.15f;

        [SerializeField, Tooltip("Sans module de placement : distance, en mètres, de l'ancre du contenu posée devant le joueur.")]
        float m_FrontAnchorDistance = 0.6f;

        [SerializeField, Tooltip("Sans module de placement : hauteur au-dessus du sol, en mètres, de l'ancre du contenu.")]
        float m_FrontAnchorHeight = 0.8f;

        const string k_KitTable = "Kit";   // Table de textes du Kit (module de langues).

        MRContext m_Services;
        StartupPipeline m_Pipeline;
        bool m_PipelineStarted;
        float m_TextsWait;
        List<string> m_StartProblems;
        StatusModel m_Status;
        XpContext m_Context;
        IXpContent m_PendingContent;
        IXpContent m_Started;
        FrontAnchor m_DefaultAnchor;

        // Services of the modules, read once after Install (null when the module is not there).
        IContentAnchor m_Anchor;
        ISharedSession m_Session;
        IRoleChoice m_Roles;
        ICornerPicking m_Coloc;
        ITableHeightCheck m_Height;
        IBoardSurface m_Surface;

        // Panel.
        VisualTreeAsset m_WelcomeTree;
        VisualElement m_Bound;
        bool m_ShowingAdmin;
        string m_WelcomePlacedOn = "?";   // Surface where the welcome panel was last placed ("?" = never).

        /// <summary>The start-up steps of this XP (null before <c>Start</c>, or when the modules are misdeclared).</summary>
        public StartupPipeline Pipeline => m_Pipeline;

        public XpContext Context => m_Context;

        void Start()
        {
            if (m_Definition == null)
            {
                Debug.LogError("XpBootstrap: no ExperienceDefinition assigned", this);
                enabled = false;
                return;
            }
            // Couleurs de l'XP pour tous les éléments 3D du Kit, même ceux que le contenu créera plus tard.
            MRThemePalette.Set(new ThemePalette(m_Definition.Primary, m_Definition.Accent, m_Definition.Background));
            if (m_Definition.Theme != null)
            {
                Evaveo.MRKit.UI.MRThemes.Current = m_Definition.Theme;
                // Une seule source : le thème de la fiche sur TOUS les panneaux de la scène de l'XP (boussole, barres,
                // fiches…), pas seulement ceux dont le code appelle MRThemes (2026-12-10 : Egypte en gardait trois au
                // style par défaut du Kit).
                foreach (var root in gameObject.scene.GetRootGameObjects())
                    Evaveo.MRKit.UI.MRThemes.Apply(root, m_Definition.Theme);
            }

            if (m_WelcomePanel != null)
            {
                m_WelcomeTree = m_WelcomePanel.visualTreeAsset;
                ApplyTheme(m_WelcomePanel);
                // The welcome panel lives in each XP's scene: its buttons get their 3D keys here, not per scene.
                if (m_WelcomePanel.GetComponent<Evaveo.MRKit.UI.MRKeyLayer>() == null)
                    m_WelcomePanel.gameObject.AddComponent<Evaveo.MRKit.UI.MRKeyLayer>();
                StartupEvents.RaiseWelcomePanelReady(m_WelcomePanel);   // Navigateur : le module Desktop le cache.
            }

            // Every XP's panels (welcome, library, steps) are pointed at by the ray: the rig ships far casting off
            // (tabletop UI was poked) and each content had to switch it on; the hub never did (PICO, 2026-12-04).
            Evaveo.MRKit.UI.XrUiSetup.EnableFarPointing();

            m_Status = new StatusModel();
            if (m_StatusBar != null)
                m_StatusBar.Attach(m_Status);
            else
                Debug.LogError("XpBootstrap: no status bar (m_StatusBar empty): start-up messages and exits are only logged. " +
                               "Put Kit/UI/Prefabs/PF_MRStatusBar in the scene and link it.", this);

            m_Services = new MRContext();
            m_Services.Register(new MRHost { Root = gameObject, Text = L });
            m_Services.Register(m_Status);
            m_Services.Register(m_Definition);   // NetModule reads the XP's id here.
            m_Services.Register(new RequiredPermissions());   // filled by the modules (Platform.Meta : USE_SCENE).
            // The context is built after Install (it reads the modules' services): the hooks read it when called.
            m_Services.Register(new SessionHooks
            {
                Validate = (key, value) => m_Context == null || m_Context.Validate(key, value),
                Extra = (peer, line) => m_Context != null && m_Context.HandleExtra(peer, line),
            });

            var steps = new List<IStartupStep>();
            foreach (var module in ModulesOf(m_Definition))
                module.Install(m_Services, steps);

            if (!m_Services.TryGet(out m_Anchor))
            {
                var anchor = new GameObject("Content Anchor").transform;
                anchor.SetParent(transform, false);
                m_DefaultAnchor = new FrontAnchor(anchor, m_FrontAnchorDistance, m_FrontAnchorHeight);
                m_Anchor = m_DefaultAnchor;
                m_Services.Register(m_Anchor);
            }
            m_Services.TryGet(out m_Session);
            m_Services.TryGet(out m_Roles);
            m_Services.TryGet(out m_Coloc);
            m_Services.TryGet(out m_Height);
            m_Services.TryGet(out m_Surface);

            m_Context = new XpContext(m_Definition, m_Services);

            steps.Add(new ContentStep(() => m_Content as IXpContent, content => m_PendingContent = content, ReloadScene));
            if (m_Content != null && !(m_Content is IXpContent))
                Debug.LogError("XpBootstrap: m_Content does not implement IXpContent", this);

            var problems = new List<string>(ExitRule.Unknown(m_Definition.ExitRules, steps));
            var policy = ExitRule.ToPolicy(m_Definition.ExitRules);
            try
            {
                m_Pipeline = new StartupPipeline(steps, policy, m_StepStallSeconds);
            }
            catch (System.InvalidOperationException e)
            {
                // Two modules giving the same step, a step without exits, or an exit rule naming an unknown exit: nothing can start.
                problems.Insert(0, e.Message);
                Report(problems);
                return;
            }

            // Même sans barre d'état posée dans la scène, un échec de démarrage laisse une trace dans le log.
            m_Pipeline.StepFailed += (step, reason) =>
                Debug.LogError($"XpBootstrap: étape de démarrage « {step.Id} » en échec : {reason}", this);
            m_StartProblems = problems;
            // Les étapes lisent leurs textes au Begin : attendre la table du Kit (Update), au plus m_TextsTimeoutSeconds.
            if (TextSources.Current.IsReady(k_KitTable))
                StartPipeline();
        }

        /// <summary>
        /// The modules of the sheet: its enabled configs, in the sheet's order, each one's <c>CreateModule()</c>.
        /// </summary>
        public static IReadOnlyList<IMRModule> ModulesOf(ExperienceDefinition def)
        {
            var modules = new List<IMRModule>();
            if (def == null)
                return modules;
            var platform = PlatformModules.CreateCurrent(out var platformId);
            foreach (var config in def.Modules)
            {
                if (config == null || !config.Enabled)
                    continue;
                // Module de plateforme : celui du casque courant seulement (voir PlatformModules).
                if (platform != null && PlatformModules.IsPlatform(config.ModuleId))
                {
                    if (config.ModuleId != platformId)
                        continue;
                    modules.Add(config.CreateModule());   // celui de la fiche, avec ses réglages
                    platform = null;
                    continue;
                }
                modules.Add(config.CreateModule());
            }
            if (platform != null)
                modules.Add(platform);   // casque absent de la fiche (XP publiée depuis l'autre marque)
            return modules;
        }

        void StartPipeline()
        {
            m_PipelineStarted = true;
            m_Status.Bind(m_Pipeline);
            Report(m_StartProblems);
            m_StartProblems = null;
            m_Pipeline.Start();
        }

        /// <summary>
        /// A misdeclared start-up (exit rules, modules): each line once in the log, and all of them kept on the status
        /// bar as a notice for as long as the XP runs (the pipeline's statuses no longer replace them).
        /// </summary>
        void Report(IReadOnlyList<string> problems)
        {
            m_Status.SetNotice(problems);
            foreach (var problem in m_Status.NoticeLines)
                Debug.LogError($"XpBootstrap: {problem}", this);
        }

        void OnDestroy()
        {
            Evaveo.MRKit.Core.Modules.BoardVisibility.Hold(false);
            m_Started?.End();
            if (m_Definition != null && MRThemePalette.Current is { } p && p.Primary == m_Definition.Primary && p.Background == m_Definition.Background)
                MRThemePalette.Clear();
            if (m_Definition != null && Evaveo.MRKit.UI.MRThemes.Current == m_Definition.Theme)
                Evaveo.MRKit.UI.MRThemes.Current = null;
        }

        /// <summary>The XP's theme on a copy of the panel settings (the shared asset is never written).</summary>
        void ApplyTheme(UIDocument document)
        {
            if (m_Definition.Theme == null || document.panelSettings == null || document.panelSettings.themeStyleSheet == m_Definition.Theme)
                return;
            var settings = Instantiate(document.panelSettings);
            settings.name = document.panelSettings.name + " (" + m_Definition.Id + ")";
            settings.themeStyleSheet = m_Definition.Theme;
            document.panelSettings = settings;
        }

        /// <summary>Give the table's heading again (pinch two corners): for a menu of the XP, or the welcome panel.</summary>
        public void Reorient()
        {
            if (m_Coloc != null)
                m_Coloc.Reorient();
        }

        // --------------------------------------------------------------------------- update

        void Update()
        {
            if (m_Pipeline == null)
                return;
            if (!m_PipelineStarted)
            {
                // Plafonné : la 1re frame porte tout le chargement de la scène (10 s en Editor), pas une attente.
                m_TextsWait += Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);
                var ready = TextSources.Current.IsReady(k_KitTable);
                if (!ready && m_TextsWait < m_TextsTimeoutSeconds)
                    return;
                if (!ready)
                    Debug.LogWarning($"XpBootstrap: table de textes « {k_KitTable} » pas chargée après " +
                                     $"{m_TextsTimeoutSeconds} s : démarrage quand même.", this);
                StartPipeline();
            }

            m_Pipeline.Tick(Time.deltaTime);
            UpdateBoardHold();
            if (m_Session != null)
                m_Context.Role = m_Session.Role;   // Takeover / step-down: the election's role, as before.
            if (m_PendingContent != null)
                StartContent();

            UpdatePanel();
        }

        bool m_RoleDone;

        // Plateau retenu caché jusqu'au choix du rôle : relâché dès qu'une étape d'après la session tourne, ou à la fin.
        void UpdateBoardHold()
        {
            if (!m_RoleDone)
            {
                var current = m_Pipeline.Current;
                m_RoleDone = !m_HideBoardUntilRole || Running || (current != null && current.Phase > StartupPhase.Session);
            }
            Evaveo.MRKit.Core.Modules.BoardVisibility.Hold(!m_RoleDone);
        }

        // -------------------------------------------------------------------------- content

        static void ReloadScene()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            UnityEngine.SceneManagement.SceneManager.LoadScene(scene.buildIndex);
#endif
        }

        /// <summary>
        /// The content step reached: the content begins once the board exists (placed in front, the board waits for the
        /// head to be tracked).
        /// </summary>
        void StartContent()
        {
            if (m_DefaultAnchor != null && !m_DefaultAnchorPlaced)
            {
                var camera = Camera.main;
                if (camera == null)
                    return;
                m_DefaultAnchor.PlaceInFront(camera.transform.position, camera.transform.forward);
                m_DefaultAnchorPlaced = true;
            }
            var board = m_Anchor?.Anchor;
            if (board == null)
                return;

            var content = m_PendingContent;
            m_PendingContent = null;
            m_Context.Board = board;
            // The points of interaction take the XP's colour.
            foreach (var tint in board.GetComponentsInChildren<IThemeTint>(true))
                tint.SetColor(m_Definition.Primary);
            m_Context.Role = m_Session?.Role ?? NetRole.Solo;
            m_Context.Validator = m_Content as IXpRequestValidator;
            m_Started = content;
            m_Started.Begin(m_Context);
            if (XpHub.CanReturn && m_HubButton == null)
                m_HubButton = XpHub.SpawnButton(board);   // ouverte depuis le Hub : bouton de retour au coin du plateau
            StartupEvents.RaiseContentStarted(gameObject, board);   // Navigateur : caméra orbitale (module Desktop).
        }

        bool m_DefaultAnchorPlaced;
        Evaveo.MRKit.UI.MRButtonPanel m_HubButton;
    }

}
