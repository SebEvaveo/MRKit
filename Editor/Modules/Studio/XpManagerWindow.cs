using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Gestionnaire d'XP : catalogue des XP à gauche, en-tête de l'XP choisie, navigation verticale par catégorie
    /// (Fiche, Modules, Builds, Optimisation, Langues, Éclairage…) ; en haut, deux espaces :
    /// « Expériences » (tout ça) et « Hubs et publication » (tout le projet : <see cref="HubsTab"/>), barre de statut et journal en bas.
    /// Aucune logique ici : chaque bouton appelle une action statique du kit (« OK … » / « ERREUR … »).
    /// Les titres de section (<c>.xp-title</c>) posés par les onglets sont regroupés en cartes (<see cref="Cardify"/>).
    /// </summary>
    public sealed class XpManagerWindow : EditorWindow
    {
        const string Folder = "Packages/com.evaveo.mrkit/Editor/Modules/Studio";
        const string k_TabPref = "GodMode.XpManager.Tab";
        const string k_SelectedPref = "GodMode.XpManager.Selected";
        const string k_SpacePref = "GodMode.XpManager.Hubs";
        // Roots that are not pages of the navigation: shown on another page (delivery → Builds) or in their own space.
        static readonly Dictionary<string, string> k_HostPage = new() { ["delivery-root"] = "tab-build", ["hubs-root"] = "hubs-root" };
        bool m_HubsSpace;

        /// <summary>Id de l'XP sélectionnée dans la fenêtre (vide si aucune).</summary>
        internal static string SelectedId => EditorPrefs.GetString(k_SelectedPref, "");
        const int k_LogMax = 50;

        /// <summary>Pages de la navigation : (nom de l'élément de page, libellé, icône intégrée de l'Editor).</summary>
        static readonly (string page, string label, string icon)[] k_BasePages =
        {
            ("page-presentation", "Fiche", "d_ScriptableObject Icon"),
            ("modules-root", "Modules", "d_Package Manager"),
            ("tab-build", "Builds", "d_BuildSettings.Standalone.Small"),
            ("optimisation-root", "Optimisation", "d_Profiler.CPU"),
        };

        // Pages de la navigation : celles de base, puis celles des onglets apportés par un module ([XpTabForModule]).
        readonly List<(string page, string label, string icon)> m_Pages = new();
        // Classe de l'onglet qui remplit chaque page : sa visibilité suit le module de la fiche (ModuleGate).
        readonly Dictionary<string, System.Type> m_PageTab = new();
        // Page of each tool-section key (IXpToolSection.Tab): built-in ones, then those of the module tabs.
        readonly Dictionary<string, string> m_SectionPages = new() { [XpToolSections.Optimisation] = "optimisation-root", [XpToolSections.Build] = "tab-build" };
        readonly List<string> m_AllIds = new();
        readonly List<string> m_Ids = new();
        readonly List<IXpTab> m_Tabs = new();
        // Page of each tab: only the tab on screen is refreshed, the others when their page is opened (Show is costly).
        readonly Dictionary<IXpTab, string> m_TabPage = new();
        readonly HashSet<IXpTab> m_StaleTabs = new();
        int m_Page;
        // The XP list is re-read only when the project changed (FindAssets over Assets/XPs: ~0,7 s).
        bool m_CatalogDirty = true;
        Core.ExperienceDefinition m_InspectedDef;
        readonly List<VisualElement> m_NavItems = new();
        string m_Selected;
        string m_Filter = "";
        ListView m_List;
        VisualElement m_Inspector, m_Status, m_Log;
        Label m_Message, m_StatusIcon, m_BuildInfo;

        [MenuItem("MRKit/Gestionnaire d'XP")]
        static void Open()
        {
            var window = GetWindow<XpManagerWindow>("Gestionnaire d'XP");
            window.minSize = new Vector2(760, 420);
        }

        void CreateGUI()
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>($"{Folder}/XpManagerWindow.uxml");
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{Folder}/XpManagerWindow.uss");
            tree.CloneTree(rootVisualElement);
            rootVisualElement.styleSheets.Add(style);
            rootVisualElement.style.flexGrow = 1;
            var ui = rootVisualElement;

            // Catalogue
            m_List = ui.Q<ListView>("xp-list");
            m_Inspector = ui.Q("xp-inspector");
            m_List.makeItem = MakeItem;
            m_List.bindItem = (e, i) => BindItem(e, m_Ids[i]);
            m_List.itemsSource = m_Ids;
            m_List.selectionChanged += _ =>
            {
                if (m_List.selectedIndex < 0 || m_List.selectedIndex >= m_Ids.Count) return;
                m_Selected = m_Ids[m_List.selectedIndex];
                EditorPrefs.SetString(k_SelectedPref, m_Selected);
                ShowInspector();
            };
            var search = ui.Q<TextField>("xp-search");
            search.textEdition.placeholder = "Rechercher…";
            search.RegisterValueChangedCallback(e => { m_Filter = e.newValue ?? ""; ApplyFilter(); });
            var newId = ui.Q<TextField>("new-id");
            newId.textEdition.placeholder = "Id de la nouvelle XP";
            ui.Q<Button>("btn-new").clicked += () => { Say(XpCatalog.Create(newId.value)); Refresh(newId.value); };

            // Statut et journal
            m_Status = ui.Q("status");
            m_StatusIcon = ui.Q<Label>("status-icon");
            m_Message = ui.Q<Label>("message");
            m_Log = ui.Q("log");
            ui.Q<Button>("btn-log").clicked += () => m_Log.EnableInClassList("xp-log--on", !m_Log.ClassListContains("xp-log--on"));

            // En-tête et fiche
            var boardName = ui.Q<TextField>("board-name");
            ui.Q<Button>("btn-board").clicked += () => Run(id => XpCatalog.CreateBoard(id, boardName.value));
            ui.Q<Button>("btn-open").clicked += () => Run(XpCatalog.Open);
            ui.Q<Button>("btn-theme").clicked += () => Run(XpCatalog.ApplyTheme);
            ui.Q<Button>("btn-scene").clicked += () => { Run(XpCatalog.MakeBuildScene); m_List.RefreshItems(); };

            // Build et casques
            m_BuildInfo = ui.Q<Label>("build-info");
            var dev = ui.Q<Toggle>("build-dev");
            System.Func<string, string> buildRun = id => XpBuild.Build(id, null, true, dev.value, XpBuildOptions.Vr);
            ui.Q<Button>("btn-header-run").clicked += () => Run(buildRun);
            ui.Q<Button>("btn-build-run").clicked += () => Run(buildRun);
            ui.Q<Button>("btn-build").clicked += () => Run(id => XpBuild.Build(id, null, false, dev.value, XpBuildOptions.Vr));
            ui.Q<Button>("btn-apk").clicked += () => Run(id =>
            {
                var path = EditorUtility.SaveFilePanel("APK", XpBuild.BuildsFolder, id, "apk");
                return string.IsNullOrEmpty(path) ? "Build annulé." : XpBuild.Build(id, path, false, dev.value, XpBuildOptions.Vr);
            });
            ui.Q<Button>("btn-folder").clicked += () => Run(id =>
            {
                var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(XpBuild.BuildsFolder, id));
                System.IO.Directory.CreateDirectory(dir);
                EditorUtility.RevealInFinder(dir + "/");
                return "OK " + dir;
            });
            ui.Q<Button>("btn-install").clicked += () => Run(id => XpBuild.Install(id));
            ui.Q<Button>("btn-launch").clicked += () => Run(XpBuild.Launch);
            ui.Q<Button>("btn-installed").clicked += () => Run(XpBuild.InstalledVersion);
            ui.Q<Button>("btn-measure").clicked += () => Run(id => XpBuild.Measure(id));
            ui.Q<Button>("btn-devices").clicked += () => { RefreshDevices(); Say(XpBuild.Devices()); };
            RefreshDevices();

            // Onglets remplis par leur propre classe, puis sections des modules optionnels
            m_Pages.Clear();
            m_Pages.AddRange(k_BasePages);
            foreach (var (tab, rootName) in TabsWithRoots().Concat(ModuleTabs()))
            {
                tab.Build(ui.Q(rootName), Say);
                m_Tabs.Add(tab);
                m_TabPage[tab] = k_HostPage.TryGetValue(rootName, out var host) ? host : rootName;
                m_PageTab[rootName] = tab.GetType();
            }
            AddToolSections();
            foreach (var (page, _, _) in m_Pages)
                Cardify(PageContent(page), 0);
            Cardify(ui.Q("delivery-root"), 0);
            Cardify(PageContent("hubs-root"), 0);
            ui.Q<Button>("space-xp").clicked += () => ShowSpace(false);
            ui.Q<Button>("space-hubs").clicked += () => ShowSpace(true);

            PendingModuleAdd.Finished -= OnModuleAddFinished;
            PendingModuleAdd.Finished += OnModuleAddFinished;
            BuildNav();
            ShowPage(Mathf.Clamp(EditorPrefs.GetInt(k_TabPref, 0), 0, m_Pages.Count - 1));
            Say("Prêt.");
            Refresh(EditorPrefs.GetString(k_SelectedPref, null));
            ShowSpace(EditorPrefs.GetBool(k_SpacePref, false));
        }

        /// <summary>« Expériences » (liste, XP sélectionnée et ses pages) ou « Hubs et publication » (tout le projet).</summary>
        void ShowSpace(bool hubs)
        {
            m_HubsSpace = hubs;
            EditorPrefs.SetBool(k_SpacePref, hubs);
            var ui = rootVisualElement;
            ui.Q("xp-body").style.display = hubs ? DisplayStyle.None : DisplayStyle.Flex;
            ui.Q("hubs-root").style.display = hubs ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q("space-xp").EnableInClassList("xp-space--on", !hubs);
            ui.Q("space-hubs").EnableInClassList("xp-space--on", hubs);
            if (hubs)
                foreach (var tab in m_Tabs.Where(t => m_TabPage.TryGetValue(t, out var p) && p == "hubs-root"))
                    tab.Show(null);
            else ShowTabs();
        }

        // ---------------------------------------------------------------- Navigation

        void BuildNav()
        {
            var nav = rootVisualElement.Q("xp-nav");
            for (var i = 0; i < m_Pages.Count; i++)
            {
                var index = i;
                var item = new VisualElement();
                item.AddToClassList("xp-nav-item");
                var icon = EditorGUIUtility.IconContent(m_Pages[i].icon)?.image;
                if (icon != null)
                {
                    var image = new Image { image = icon };
                    image.AddToClassList("xp-nav-icon");
                    item.Add(image);
                }
                var label = new Label(m_Pages[i].label);
                label.AddToClassList("xp-nav-label");
                item.Add(label);
                item.RegisterCallback<ClickEvent>(_ => ShowPage(index));
                nav.Add(item);
                m_NavItems.Add(item);
            }
        }

        void ShowPage(int index)
        {
            m_Page = index;
            EditorPrefs.SetInt(k_TabPref, index);
            for (var i = 0; i < m_Pages.Count; i++)
            {
                m_NavItems[i].EnableInClassList("xp-nav-item--on", i == index);
                rootVisualElement.Q(m_Pages[i].page).EnableInClassList("xp-page--on", i == index);
            }
            ShowStaleTabs();
        }

        VisualElement PageContent(string page)
        {
            var element = rootVisualElement.Q(page);
            return element is ScrollView scroll ? scroll.contentContainer : element;
        }

        /// <summary>
        /// Regroupe chaque titre <c>.xp-title</c> et les éléments qui le suivent dans une carte. Un conteneur sans
        /// titre direct est parcouru (deux niveaux) : c'est là que les onglets posent leurs propres sections.
        /// Les éléments déjà dans une carte n'en créent pas de nouvelle (leurs titres deviennent des sous-titres).
        /// </summary>
        static void Cardify(VisualElement container, int depth)
        {
            if (container == null) return;
            var children = container.Children().ToList();
            if (!children.Any(c => c.ClassListContains("xp-title")))
            {
                if (depth < 2)
                    foreach (var child in children.Where(c => !(c is TextElement)))
                        Cardify(child, depth + 1);
                return;
            }

            VisualElement card = null;
            foreach (var child in children)
            {
                if (child.ClassListContains("xp-title"))
                {
                    card = new VisualElement();
                    card.AddToClassList("xp-card");
                    container.Insert(container.IndexOf(child), card);
                    child.RemoveFromClassList("xp-title");
                    child.AddToClassList("xp-card-header");
                    if (child is Label title) title.text = title.text.ToUpperInvariant();
                    child.style.marginTop = StyleKeyword.Null;
                }
                if (card != null) card.Add(child);
            }
        }

        // ---------------------------------------------------------------- Catalogue

        static VisualElement MakeItem()
        {
            var item = new VisualElement();
            item.AddToClassList("xp-item");
            var dot = new VisualElement { name = "dot" };
            dot.AddToClassList("xp-item-dot");
            var text = new VisualElement { style = { flexGrow = 1, flexShrink = 1, overflow = Overflow.Hidden } };
            var name = new Label { name = "name" };
            name.AddToClassList("xp-item-name");
            var sub = new Label { name = "sub" };
            sub.AddToClassList("xp-item-sub");
            text.Add(name);
            text.Add(sub);
            var star = new Label("BUILD") { name = "star", tooltip = "Scène de cette XP = scène du build." };
            star.AddToClassList("xp-item-star");
            var delivery = new Label { name = "delivery" };
            delivery.AddToClassList("xp-item-star");
            item.Add(dot);
            item.Add(text);
            item.Add(delivery);
            item.Add(star);
            return item;
        }

        static void BindItem(VisualElement item, string id)
        {
            var def = XpCatalog.Find(id);
            var display = def != null && !string.IsNullOrEmpty(def.DisplayName) ? def.DisplayName : id;
            item.Q<Label>("name").text = display;
            item.Q<Label>("sub").text = def == null ? id : (display == id ? $"v{def.StudioRead().AppVersion}" : $"{id} · v{def.StudioRead().AppVersion}");
            item.Q("dot").style.backgroundColor = def != null ? def.Primary : Color.gray;
            item.Q("star").style.display = def != null && IsBuildScene(def) ? DisplayStyle.Flex : DisplayStyle.None;
            // Livraison : APK propre, données pour le Hub, ou le Hub lui-même (choix dans l'onglet Build).
            var delivery = item.Q<Label>("delivery");
            var mode = def?.Studio()?.Delivery;
            delivery.text = mode == Core.Modules.XpDelivery.Data ? "HUB" : mode == Core.Modules.XpDelivery.Host ? "APK UNIQUE" : "APK";
            delivery.tooltip = mode == Core.Modules.XpDelivery.Data ? "Livrée en données dans la bibliothèque du Hub."
                : mode == Core.Modules.XpDelivery.Host ? "C'est l'APK unique (bibliothèque)." : "Livrée dans son propre APK.";
            delivery.style.display = def?.Studio() != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        static bool IsBuildScene(Core.ExperienceDefinition def)
        {
            var path = XpCatalog.ScenePathOf(def);
            return !string.IsNullOrEmpty(path) && EditorBuildSettings.scenes.Any(s => s.enabled && s.path == path);
        }

        void OnEnable() => EditorApplication.projectChanged += MarkCatalogDirty;
        void OnDisable()
        {
            EditorApplication.projectChanged -= MarkCatalogDirty;
            PendingModuleAdd.Finished -= OnModuleAddFinished;
        }

        // Module added after its Unity packages arrived (domain reload in between): report it and refresh the tabs.
        void OnModuleAddFinished(string message)
        {
            if (m_Message == null) return;
            Say(message);
            ShowTabs();
        }
        void MarkCatalogDirty() => m_CatalogDirty = true;

        void Refresh(string select)
        {
            if (m_CatalogDirty || select != null && !m_AllIds.Contains(select))
            {
                m_CatalogDirty = false;
                m_AllIds.Clear();
                var lines = XpCatalog.List().Split('\n').Skip(1);
                m_AllIds.AddRange(lines.Select(l => l.Split('\t')[0].Trim()).Where(s => !string.IsNullOrEmpty(s)));
            }
            if (select != null) m_Selected = select;
            if (m_Selected != null && !m_AllIds.Contains(m_Selected)) m_Selected = null;
            ApplyFilter();
            ShowInspector();
        }

        void ApplyFilter()
        {
            m_Ids.Clear();
            m_Ids.AddRange(m_AllIds.Where(Matches));
            m_List.Rebuild();
            var index = m_Selected == null ? -1 : m_Ids.IndexOf(m_Selected);
            if (index >= 0) m_List.SetSelectionWithoutNotify(new[] { index });
            else m_List.ClearSelection();
        }

        bool Matches(string id)
        {
            if (string.IsNullOrWhiteSpace(m_Filter)) return true;
            var f = m_Filter.Trim();
            var def = XpCatalog.Find(id);
            return id.IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0
                   || (def != null && !string.IsNullOrEmpty(def.DisplayName)
                       && def.DisplayName.IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // ---------------------------------------------------------------- XP sélectionnée

        void ShowInspector()
        {
            var def = m_Selected == null ? null : XpCatalog.Find(m_Selected);
            // Same fiche: the InspectorElement already follows its values, rebuilding it costs ~0,5 s for nothing.
            if (def != null && def == m_InspectedDef && m_Inspector.childCount > 0)
            {
                ShowHeader();
                ShowBuildInfo();
                ShowTabs();
                return;
            }
            m_InspectedDef = def;
            m_Inspector.Clear();
            if (def != null)
            {
                // Champs propres de la fiche seulement : modules dans l'onglet Modules, version dans l'onglet Build.
                m_Inspector.Add(XpDefinitionEditor.CoreSheet(def, () => { ShowHeader(); ShowBuildInfo(); m_List.RefreshItems(); }));
            }
            else m_Inspector.Add(new Label("Sélectionner une XP dans la liste."));
            ShowHeader();
            ShowBuildInfo();
            ShowTabs();
        }

        void ShowHeader()
        {
            var ui = rootVisualElement;
            var def = m_Selected == null ? null : XpCatalog.Find(m_Selected);
            ui.Q<Label>("header-name").text = def == null ? "Aucune XP sélectionnée"
                : string.IsNullOrEmpty(def.DisplayName) ? def.Id : def.DisplayName;
            var version = ui.Q<Label>("header-version");
            version.text = def == null ? "" : $"v{def.StudioRead().AppVersion}  ·  code {def.StudioRead().VersionCode}";
            version.style.display = def == null ? DisplayStyle.None : DisplayStyle.Flex;
            ui.Q<Label>("header-package").text = def == null ? "" : def.StudioRead().PackageId;
            ui.Q("header-buildscene").style.display = def != null && IsBuildScene(def) ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q("header-swatch").style.backgroundColor = def != null ? def.Primary : new Color(0.3f, 0.32f, 0.37f);
            foreach (var name in new[] { "btn-open", "btn-scene", "btn-header-run" })
                ui.Q(name).SetEnabled(def != null);
        }

        void ShowBuildInfo()
        {
            if (m_BuildInfo == null) return;
            var def = m_Selected == null ? null : XpCatalog.Find(m_Selected);
            if (def == null) { m_BuildInfo.text = "Sélectionner une XP."; return; }
            var next = def.StudioRead().AutoIncrement ? Core.Modules.BuildConfig.NextVersion(def.StudioRead().AppVersion) : def.StudioRead().AppVersion;
            var code = def.StudioRead().AutoIncrement ? def.StudioRead().VersionCode + 1 : def.StudioRead().VersionCode;
            var last = XpBuild.LastApk(def.Id);
            m_BuildInfo.text = $"<b>v{def.StudioRead().AppVersion}</b> (code {def.StudioRead().VersionCode})  →  prochain build <b>v{next}</b> (code {code})"
                               + (def.StudioRead().AutoIncrement ? "" : "  — incrément automatique désactivé")
                               + $"\nSortie : {XpBuild.DefaultApkPath(def.Id, next)}"
                               + $"\nDernier APK : {(string.IsNullOrEmpty(last) ? "aucun" : last)}";
        }

        void ShowTabs()
        {
            ApplyModuleGate();
            // Only the page on screen; the others are refreshed when opened.
            foreach (var tab in m_Tabs)
                m_StaleTabs.Add(tab);
            ShowStaleTabs();
        }

        void ShowStaleTabs()
        {
            if (m_TabPage.Count == 0) return;
            var page = m_HubsSpace ? "hubs-root" : m_Pages[m_Page].page;
            var def = m_Selected == null ? null : XpCatalog.Find(m_Selected);
            foreach (var tab in m_Tabs)
            {
                if (!m_StaleTabs.Contains(tab) || !m_TabPage.TryGetValue(tab, out var p) || p != page) continue;
                m_StaleTabs.Remove(tab);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                tab.Show(def);
                if (watch.ElapsedMilliseconds > 500)
                    Debug.LogWarning($"[Gestionnaire d'XP] onglet {tab.GetType().Name} : {watch.ElapsedMilliseconds} ms pour s'afficher");
            }
        }

        /// <summary>One check box per authorised headset: unchecked ones are skipped by install, launch and measure.</summary>
        void RefreshDevices()
        {
            var list = rootVisualElement.Q("device-list");
            list.Clear();
            var devices = XpBuild.ConnectedDevices();
            if (devices.Length == 0) list.Add(new Label("Aucun casque autorisé.") { style = { color = new Color(0.55f, 0.57f, 0.63f) } });
            foreach (var (serial, model) in devices)
            {
                var toggle = new Toggle(string.IsNullOrEmpty(model) ? serial : $"{model} ({serial})")
                    { value = XpBuild.IsDeviceSelected(serial) };
                toggle.style.marginRight = 14;
                toggle.RegisterValueChangedCallback(e => XpBuild.SetDeviceSelected(serial, e.newValue));
                list.Add(toggle);
            }
        }

        /// <summary>Hides the pages whose tab belongs to a module the fiche does not have enabled.</summary>
        void ApplyModuleGate()
        {
            if (m_NavItems.Count != m_Pages.Count) return;
            var def = m_Selected == null ? null : XpCatalog.Find(m_Selected);
            for (var i = 0; i < m_Pages.Count; i++)
            {
                var visible = !m_PageTab.TryGetValue(m_Pages[i].page, out var type) || ModuleGate.TabVisible(type, def);
                m_NavItems[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible && i == m_Page) ShowPage(0);
            }
        }

        /// <summary>
        /// Tabs brought by a module (<see cref="XpTabForModuleAttribute"/> on an <see cref="IXpTab"/> that is not
        /// built in): a page is created for each one, after « Langues ».
        /// </summary>
        IEnumerable<(IXpTab tab, string root)> ModuleTabs()
        {
            var builtIn = new HashSet<System.Type>(TabsWithRoots().Select(t => t.tab.GetType()));
            var pages = rootVisualElement.Q("xp-pages");
            var at = m_Pages.Count;
            foreach (var type in TypeCache.GetTypesWithAttribute<XpTabForModuleAttribute>()
                         .Where(t => typeof(IXpTab).IsAssignableFrom(t) && !t.IsAbstract && !builtIn.Contains(t))
                         .OrderBy(t => t.FullName))
            {
                IXpTab tab;
                try { tab = (IXpTab)System.Activator.CreateInstance(type); }
                catch (System.Exception e) { Debug.LogException(e); continue; }
                var attribute = (XpTabForModuleAttribute)System.Attribute.GetCustomAttribute(type, typeof(XpTabForModuleAttribute));
                var name = "module-" + type.FullName;
                var page = new ScrollView(ScrollViewMode.Vertical) { name = name, horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                page.AddToClassList("xp-page");
                pages.Add(page);
                m_Pages.Insert(at++, (name, attribute.Label ?? attribute.ModuleId, attribute.Icon ?? "d_Package Manager"));
                if (!string.IsNullOrEmpty(attribute.Sections)) m_SectionPages[attribute.Sections] = name;
                yield return (tab, name);
            }
        }

        /// <summary>The tabs filled by their own class, and the element of the window each one fills.</summary>
        static IEnumerable<(IXpTab tab, string root)> TabsWithRoots()
        {
            yield return (new ModulesTab(), "modules-root");
            yield return (new DeliveryTab(), "delivery-root");
            yield return (new BuildTab(), "tab-build");
            yield return (new OptimisationTab(), "optimisation-root");
            yield return (new HubsTab(), "hubs-root");
        }

        /// <summary>
        /// Sections added by optional modules (<see cref="IXpToolSection"/>), under their tab — above the journal for
        /// a tab that offers a <see cref="IXpSectionHost"/>. Their messages also refresh the tabs (journal).
        /// </summary>
        void AddToolSections()
        {
            foreach (var section in XpToolSections.All())
            {
                if (!m_SectionPages.TryGetValue(section.Tab, out var rootName))
                    rootName = "optimisation-root";
                var host = m_Tabs.OfType<IXpSectionHost>().FirstOrDefault(h => h.Tab == section.Tab)?.SectionHost
                           ?? rootVisualElement.Q(rootName);
                if (host == null)
                    continue;
                var title = new Label(section.Title);
                title.AddToClassList("xp-title");
                host.Add(title);
                var box = new VisualElement();
                host.Add(box);
                try
                {
                    section.Build(box, message => { Say(message); ShowTabs(); });
                    m_Tabs.Add(section);
                    m_TabPage[section] = rootName;
                }
                catch (System.Exception e)
                {
                    box.Add(new Label($"ERREUR section « {section.Title} » : {e.Message}"));
                    Debug.LogException(e);
                }
            }
        }

        // ---------------------------------------------------------------- Actions et statut

        void OnFocus() { if (m_List != null) Refresh(m_Selected); }

        void Run(System.Func<string, string> action)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var message = string.IsNullOrEmpty(m_Selected) ? "ERREUR sélectionner une XP dans la liste." : action(m_Selected);
            Say(watch.Elapsed.TotalSeconds >= 1 ? $"{message}  ({watch.Elapsed.TotalSeconds:F1} s)" : message);
            ShowHeader();
            ShowBuildInfo();
        }

        void Say(string message)
        {
            message ??= "";
            var error = message.StartsWith("ERREUR");
            var ok = message.StartsWith("OK");
            m_Message.text = message;
            m_StatusIcon.text = error ? "✕" : ok ? "✓" : "•";
            m_Status.EnableInClassList("xp-status--error", error);
            m_Status.EnableInClassList("xp-status--ok", ok);

            var line = new Label($"{System.DateTime.Now:HH:mm:ss}  {message}");
            line.AddToClassList("xp-log-line");
            line.EnableInClassList("xp-log-line--error", error);
            line.EnableInClassList("xp-log-line--ok", ok);
            m_Log.Insert(0, line);
            while (m_Log.contentContainer.childCount > k_LogMax)
                m_Log.RemoveAt(m_Log.contentContainer.childCount - 1);
        }
    }
}
