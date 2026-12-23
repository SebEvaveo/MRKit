using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Flow;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// XP livrées en données (module Studio, livraison « Données ») : publication de leurs scènes en bundles
    /// Addressables avec un catalogue distant, et préparation du build de l'APK unique (empreintes du code, code
    /// des XP gardé par le linker).
    /// <para>
    /// Compatibilité : l'empreinte d'une XP = hash des sources runtime communes (projet hors dossier des XP + paquet)
    /// et de celles de son dossier. Les données publiées la portent ; l'APK unique écrit celles de son code. Une XP
    /// dont le code a changé depuis l'APK unique est refusée par le lanceur (« APK à mettre à jour »).
    /// </para>
    /// </summary>
    public static class XpDataPublisher
    {
        /// <summary>
        /// Aligne le groupe sélectionné de la fenêtre Build sur la cible active. SBP / Addressables refusent le build
        /// (« Unable to build with the current configuration », SBP ErrorException) quand l'extension de build de la
        /// cible le juge impossible ; or Windows lit le backend du groupe SÉLECTIONNÉ, que SwitchActiveBuildTarget ne
        /// change pas : resté sur Android (IL2CPP, absent du module Windows), le PC échouait (2026-12-10).
        /// </summary>
        internal static void SelectActiveGroup()
        {
            var group = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
            if (EditorUserBuildSettings.selectedBuildTargetGroup != group) EditorUserBuildSettings.selectedBuildTargetGroup = group;
        }

        /// <summary>Dossier des données publiées : <c>Builds/XpData/&lt;plateforme&gt;</c>, à servir tel quel.</summary>
        public static readonly string OutputRoot = Path.Combine(XpBuild.BuildsFolder, "XpData").Replace('\\', '/');

        const string k_Profile = "MRKit-Data";
        const string k_BuildVar = "MRKitData.BuildPath";
        const string k_LoadVar = "MRKitData.LoadPath";
        // Dossier temporaire du projet hôte pendant le build de l'APK unique (supprimé à la fin).
        const string k_Generated = "Assets/MRKitGenerated";

        /// <summary>Groupe Addressables des données d'une XP (préfixe d'id : écarté des autres builds).</summary>
        public static string GroupName(string id) => $"{id}-Data";

        /// <summary>Adresse de la scène d'une XP dans le catalogue.</summary>
        public static string SceneAddress(string id) => $"{id}/Scene";

        /// <summary>Fiches en livraison « Données ».</summary>
        public static List<ExperienceDefinition> DataXps() => AllXps()
            .Where(d => d.Studio() is { } s && s.Delivery == XpDelivery.Data).ToList();

        /// <summary>Toutes les fiches du catalogue.</summary>
        public static IEnumerable<ExperienceDefinition> AllXps()
        {
            if (!AssetDatabase.IsValidFolder(XpCatalog.Root)) yield break;
            foreach (var guid in AssetDatabase.FindAssets("t:ExperienceDefinition", new[] { XpCatalog.Root }))
            {
                var def = AssetDatabase.LoadAssetAtPath<ExperienceDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (def != null && !string.IsNullOrEmpty(def.Id)) yield return def;
            }
        }

        /// <summary>
        /// Publie l'XP <paramref name="id"/>, et elle seule, pour la bibliothèque du Hub (Android) : ses bundles et son
        /// propre catalogue dans <c>Builds/XpData/Android/&lt;Id&gt;/</c>, son entrée mise à jour dans <c>xps.json</c>
        /// (les autres XP publiées n'y sont pas touchées). Une fiche en Standalone passe en livraison « Données » :
        /// publier pour le Hub, c'est ce choix. Réussie, la publication incrémente le numéro de données de la fiche ;
        /// ratée, rien n'est consommé.
        /// </summary>
        public static string Publish(string id) => Publish(id, null);

        /// <summary>
        /// Publie pour la plateforme ACTIVE (casque = Android, PC = StandaloneWindows64, web = WebGL), si la fiche la vise
        /// et qu'aucun module n'y est injouable. <paramref name="version"/> : numéro imposé (publication multi-support,
        /// <see cref="XpDataPublishQueue"/> : un seul numéro pour tous les supports) ; null = numéro de la fiche + 1.
        /// </summary>
        public static string Publish(string id, int? version)
        {
            if (string.IsNullOrEmpty(id)) return PublishAll();
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) return "ERREUR Addressables non initialisé dans ce projet (Window > Asset Management > Addressables).";
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            id = def.Id;
            if (def.Studio() == null) return $"ERREUR fiche {id} sans module Studio.";
            var support = AndroidSupportOf(def, PlatformOf(EditorUserBuildSettings.activeBuildTarget));
            if (support == XpPlatform.None)
                return $"ERREUR cible active {EditorUserBuildSettings.activeBuildTarget} : aucun support (Android, StandaloneWindows64 ou WebGL).";
            var blocking = SupportProblem(def, support);
            if (blocking != null) return $"ERREUR {id} non publiée : {blocking}";
            if (def.Studio().Delivery == XpDelivery.Host) return $"ERREUR {id} est l'APK unique (le Hub) : il se builde, il ne se publie pas.";
            if (!def.Validate(out var invalid)) return $"ERREUR fiche {id} invalide : {invalid}";
            var scene = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scene) || !File.Exists(scene)) return $"ERREUR scène de {id} introuvable.";
            // Garde-fou : une XP publiée doit pouvoir s'ouvrir dans le Hub. Rien n'est construit si une dépendance manque.
            var problems = CheckDependencies(id, scene, settings);
            if (problems.Count > 0)
                return $"ERREUR {id} non publiée : {problems.Count} dépendance(s) que le casque n'aurait pas\n  - " + string.Join("\n  - ", problems.Take(20)) +
                       (problems.Count > 20 ? $"\n  … et {problems.Count - 20} autre(s)" : "");
            if (BuildChecks.BlockingModuleProblems(id) is { } blocked) return $"ERREUR {id} non publiée : contrôle bloquant\n  - {blocked}";
            EnsureUiShadersAlwaysIncluded();
            var switched = def.Studio().Delivery != XpDelivery.Data;
            if (switched)
            {
                def.Studio().SetDelivery(XpDelivery.Data);
                EditorUtility.SetDirty(def);
                AssetDatabase.SaveAssetIfDirty(def);
            }

            var platform = EditorUserBuildSettings.activeBuildTarget.ToString();
            var root = Path.Combine(OutputRoot, platform).Replace('\\', '/');
            var output = $"{root}/{id}";
            var profile = EnsureProfile(settings, id);
            var group = EnsureGroup(settings, def);
            var groupName = group.Name;
            // Le build recharge les assets : tout ce qui vient de la fiche est lu avant.
            var entry = new XpDataEntry
            {
                id = id,
                name = string.IsNullOrEmpty(def.DisplayName) ? id : def.DisplayName,
                scene = SceneAddress(id),
                version = version ?? def.Studio().DataVersion + 1,
                stamp = CodeStamp(id),
                description = def.Description ?? "",
                appVersion = def.Studio().AppVersion,
                modules = def.Modules.Where(m => m != null && m.Enabled).Select(m => m.ModuleId).ToList(),
                layout = TypeLayouts.ForScene(scene, new[] { AssetDatabase.GetAssetPath(def), def.Theme != null ? AssetDatabase.GetAssetPath(def.Theme) : null }),
            };
            var thumbnail = def.Thumbnail != null ? EncodePng(def.Thumbnail, 960) : null;

            // Réglages du projet le temps de la publication, restaurés ensuite.
            var savedProfile = settings.activeProfileId;
            var savedRemote = settings.BuildRemoteCatalog;
            var savedVersion = settings.OverridePlayerVersion;
            var savedCatalogBuild = settings.RemoteCatalogBuildPath.Id;
            var savedCatalogLoad = settings.RemoteCatalogLoadPath.Id;
            var savedShaderNaming = settings.BuiltInBundleNaming;
            var savedShaderCustom = settings.BuiltInBundleCustomNaming;
            var savedMonoNaming = settings.MonoScriptBundleNaming;
            var savedMonoCustom = settings.MonoScriptBundleCustomNaming;
            var included = new List<BundledAssetGroupSchema>();
            // Autres groupes propres à l'XP (« <Id>-… », ex. Experis-Videos360) : publiés avec elle, depuis l'adresse des
            // données. L'APK unique les écarte (XpBuildContentFilter) : sans ça, la scène pointe vers des bundles absents.
            var own = settings.groups
                .Where(g => g != null && g != group && g.Name.StartsWith(id + "-", StringComparison.OrdinalIgnoreCase))
                .Select(g => g.GetSchema<BundledAssetGroupSchema>()).Where(x => x != null)
                .Select(x => (Schema: x, Build: x.BuildPath.Id, Load: x.LoadPath.Id, Include: x.IncludeInBuild)).ToList();
            // Bundles communs du catalogue (MonoScripts, assets intégrés) : construits et chargés selon le groupe PAR
            // DÉFAUT. Local, ils étaient cherchés dans l'APK (« Invalid path in AssetBundleProvider … base.apk!/assets/aa »,
            // 2026-12-03) : le temps de la publication, ils suivent l'XP sur le serveur.
            var defaultSchema = settings.DefaultGroup != null ? settings.DefaultGroup.GetSchema<BundledAssetGroupSchema>() : null;
            var defaultBuild = defaultSchema?.BuildPath.Id;
            var defaultLoad = defaultSchema?.LoadPath.Id;
            try
            {
                foreach (var o in own)
                {
                    o.Schema.BuildPath.SetVariableByName(settings, k_BuildVar);
                    o.Schema.LoadPath.SetVariableByName(settings, k_LoadVar);
                }
                if (defaultSchema != null)
                {
                    defaultSchema.BuildPath.SetVariableByName(settings, k_BuildVar);
                    defaultSchema.LoadPath.SetVariableByName(settings, k_LoadVar);
                }
                if (Directory.Exists(output)) Directory.Delete(output, true);
                settings.activeProfileId = profile;
                settings.BuildRemoteCatalog = true;
                settings.OverridePlayerVersion = id;
                settings.RemoteCatalogBuildPath.SetVariableByName(settings, k_BuildVar);
                settings.RemoteCatalogLoadPath.SetVariableByName(settings, k_LoadVar);
                // Bundles communs (shaders intégrés, MonoScripts) nommés par XP : deux catalogues ne se marchent pas dessus.
                settings.BuiltInBundleNaming = BuiltInBundleNaming.Custom;
                settings.BuiltInBundleCustomNaming = id.ToLowerInvariant();
                settings.MonoScriptBundleNaming = MonoScriptBundleNaming.Custom;
                settings.MonoScriptBundleCustomNaming = id.ToLowerInvariant();
                foreach (var g in settings.groups)
                {
                    var schema = g != null ? g.GetSchema<BundledAssetGroupSchema>() : null;
                    if (schema == null) continue;
                    var mine = g == group || own.Any(o => o.Schema == schema);
                    if (own.Any(o => o.Schema == schema)) { schema.IncludeInBuild = true; continue; }
                    if (schema.IncludeInBuild == mine) continue;
                    schema.IncludeInBuild = mine;
                    if (!mine) included.Add(schema); // à remettre
                }

                SelectActiveGroup();
                AddressablesPlayerBuildResult result;
                using (XpBuild.UsePipelineOf(def))
                    AddressableAssetSettings.BuildPlayerContent(out result);
                if (!string.IsNullOrEmpty(result.Error)) return $"ERREUR publication de {id} : {result.Error}";

                var catalog = Directory.Exists(output)
                    ? Directory.GetFiles(output, $"catalog_{id}.*").Select(Path.GetFileName).FirstOrDefault(f => !f.EndsWith(".hash"))
                    : null;
                if (catalog == null) return $"ERREUR publication de {id} sans catalogue dans {output}.";
                // Garde-fou : un catalogue d'XP ne doit rien charger depuis l'APK (le Hub n'a pas ces bundles).
                var catalogText = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(output, catalog)));
                if (catalogText.Contains("Addressables.RuntimePath"))
                    return $"ERREUR publication de {id} : son catalogue charge encore des bundles depuis l'APK (chemin local) ; le Hub ne pourrait pas l'ouvrir.";

                entry.published = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                entry.catalog = $"{id}/{catalog}";
                entry.size = Directory.GetFiles(output, "*.bundle").Sum(f => new FileInfo(f).Length);
                if (thumbnail != null)
                {
                    entry.thumbnail = $"{id}/thumbnail.png";
                    File.WriteAllBytes($"{root}/{entry.thumbnail}", thumbnail);
                }

                // Manifeste : l'entrée de cette XP remplacée, les autres gardées telles quelles.
                var manifestPath = $"{root}/{XpData.ManifestFile}";
                var manifest = File.Exists(manifestPath) ? JsonUtility.FromJson<XpDataManifest>(File.ReadAllText(manifestPath)) : null;
                manifest ??= new XpDataManifest();
                manifest.xps.RemoveAll(x => x == null || string.IsNullOrEmpty(x.catalog) || string.Equals(x.id, id, StringComparison.OrdinalIgnoreCase));
                manifest.xps.Add(entry);
                manifest.xps.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.CurrentCultureIgnoreCase));
                manifest.catalog = null;
                manifest.published = entry.published;
                File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest, true), new UTF8Encoding(false));
                RemoveSharedLayout(root);

                def = XpCatalog.FindDefinition(id);
                if (def?.Studio() != null)
                {
                    def.Studio().SetDataVersion(Math.Max(def.Studio().DataVersion, entry.version));
                    EditorUtility.SetDirty(def);
                    AssetDatabase.SaveAssetIfDirty(def);
                }
                return $"OK {id} publiée (d{entry.version}, {entry.size / (1024f * 1024f):0.#} Mo) dans {output}" +
                       (switched ? " — passée en livraison « Bibliothèque du Hub »" : "") +
                       $". Bibliothèque : {string.Join(", ", manifest.xps.Select(x => x.id))}." + OwnCodeWarning(entry.layout);
            }
            catch (Exception e)
            {
                return $"ERREUR publication de {id} : {e.Message}";
            }
            finally
            {
                foreach (var schema in included) if (schema != null) schema.IncludeInBuild = true;
                foreach (var o in own)
                {
                    if (o.Schema == null) continue;
                    o.Schema.BuildPath.SetVariableById(settings, o.Build);
                    o.Schema.LoadPath.SetVariableById(settings, o.Load);
                    o.Schema.IncludeInBuild = o.Include;
                    EditorUtility.SetDirty(o.Schema);
                }
                if (defaultSchema != null)
                {
                    defaultSchema.BuildPath.SetVariableById(settings, defaultBuild);
                    defaultSchema.LoadPath.SetVariableById(settings, defaultLoad);
                    EditorUtility.SetDirty(defaultSchema);
                }
                var dataSchema = settings.FindGroup(groupName)?.GetSchema<BundledAssetGroupSchema>();
                if (dataSchema != null) dataSchema.IncludeInBuild = false;
                settings.activeProfileId = savedProfile;
                settings.BuildRemoteCatalog = savedRemote;
                settings.OverridePlayerVersion = savedVersion;
                settings.RemoteCatalogBuildPath.SetVariableById(settings, savedCatalogBuild);
                settings.RemoteCatalogLoadPath.SetVariableById(settings, savedCatalogLoad);
                settings.BuiltInBundleNaming = savedShaderNaming;
                settings.BuiltInBundleCustomNaming = savedShaderCustom;
                settings.MonoScriptBundleNaming = savedMonoNaming;
                settings.MonoScriptBundleCustomNaming = savedMonoCustom;
                EditorUtility.SetDirty(settings);
                foreach (var schema in included) if (schema != null) EditorUtility.SetDirty(schema);
                if (dataSchema != null) EditorUtility.SetDirty(dataSchema);
                AssetDatabase.SaveAssets();
                // Le contenu local construit pour la publication ne doit pas partir dans le prochain APK : il sera reconstruit.
                AddressableAssetSettings.CleanPlayerContent(settings.ActivePlayerDataBuilder);
            }
        }

        static readonly System.Text.RegularExpressions.Regex s_AssetRef =
            new(@"m_AssetGUID:\s*([0-9a-f]{32})", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// Ce dont la scène de l'XP dépend et que le casque n'aurait pas avec l'APK unique + les données de cette XP :
        /// assets ou groupes Addressables d'une autre XP (y compris les <c>AssetReference</c>, que les dépendances Unity
        /// ne voient pas), scripts éditeur ou d'une autre XP, groupe Addressables exclu de tout build. Vide = publiable.
        /// </summary>
        public static List<string> CheckDependencies(string id, string scenePath, AddressableAssetSettings settings = null)
        {
            settings ??= AddressableAssetSettingsDefaultObject.Settings;
            var problems = new List<string>();
            var xpRoot = XpCatalog.Root.TrimEnd('/') + "/";
            var others = AllXps().Select(d => d.Id).Where(x => !string.Equals(x, id, StringComparison.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            string OtherXpOfPath(string path)
            {
                if (!path.StartsWith(xpRoot, StringComparison.OrdinalIgnoreCase)) return null;
                var rest = path.Substring(xpRoot.Length);
                var slash = rest.IndexOf('/');
                var xp = slash > 0 ? rest.Substring(0, slash) : null;
                return xp != null && others.Contains(xp) ? xp : null;
            }
            string OtherXpOfGroup(string group)
            {
                var dash = group.IndexOf('-');
                return dash > 0 && others.Contains(group.Substring(0, dash)) ? group.Substring(0, dash) : null;
            }
            void CheckEntry(string guid, string from)
            {
                var entry = settings != null ? settings.FindAssetEntry(guid, true) : null;
                if (entry?.parentGroup == null) return;
                var group = entry.parentGroup.Name;
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (OtherXpOfGroup(group) is { } xp)
                    problems.Add($"{path} (groupe Addressables « {group} », XP {xp}){from}");
                else if (!group.StartsWith(id + "-", StringComparison.OrdinalIgnoreCase)
                         && entry.parentGroup.GetSchema<BundledAssetGroupSchema>() is { IncludeInBuild: false })
                    problems.Add($"{path} (groupe Addressables « {group} » exclu des builds : livré nulle part){from}");
            }

            var dependencies = AssetDatabase.GetDependencies(scenePath, true).ToList();
            // Le thème de la fiche (posé par XpBootstrap) et ce qu'il importe, même si la scène ne le voit pas.
            if (XpCatalog.FindDefinition(id) is { Theme: { } theme } && AssetDatabase.GetAssetPath(theme) is { Length: > 0 } themePath)
                dependencies.AddRange(AssetDatabase.GetDependencies(themePath, true));
            dependencies = dependencies.Distinct().ToList();
            foreach (var path in dependencies)
            {
                if (path == scenePath) continue;
                if (path.EndsWith(".uss") || path.EndsWith(".tss"))
                    problems.AddRange(BrokenStyleImports(path));
                if (OtherXpOfPath(path) is { } xp)
                {
                    problems.Add($"{path} (asset de l'XP {xp})");
                    continue;
                }
                if (path.EndsWith(".cs"))
                {
                    // Scripts éditeur (importeurs, métadonnées) : rattachés aux assets, toujours retirés du build, sans effet.
                    var assembly = UnityEditor.Compilation.CompilationPipeline.GetAssemblyNameFromScriptPath(path) ?? "";
                    if (path.Contains("/Editor/") || assembly.EndsWith(".Editor") || assembly.Contains("-Editor")) continue;
                    var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                    if (script == null || script.GetClass() == null)
                        problems.Add($"{path} (script sans classe compilée : composant manquant au casque)");
                    continue;
                }
                CheckEntry(AssetDatabase.AssetPathToGUID(path), "");
                // Références Addressables par GUID (AssetReference) : invisibles pour GetDependencies.
                if (path.EndsWith(".prefab") || path.EndsWith(".asset") || path.EndsWith(".unity"))
                    foreach (System.Text.RegularExpressions.Match m in s_AssetRef.Matches(SafeRead(path)))
                        CheckEntry(m.Groups[1].Value, $" — référencé par {Path.GetFileName(path)}");
            }
            foreach (System.Text.RegularExpressions.Match m in s_AssetRef.Matches(SafeRead(scenePath)))
                CheckEntry(m.Groups[1].Value, $" — référencé par {Path.GetFileName(scenePath)}");
            return problems.Distinct().ToList();
        }

        static readonly System.Text.RegularExpressions.Regex s_StyleImport =
            new(@"@import\s+url\(\s*[""']?([^""')]+)[""']?\s*\)", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// Les <c>@import url(...)</c> d'une feuille de style (.uss / .tss) qui ne mènent à aucun fichier. Unity n'en dit
        /// rien au casque : le thème entier tombe et les panneaux reprennent le style par défaut (cas du 2026-12-07 :
        /// GalloRomaine.tss importait encore <c>/Assets/Kit/UI/Styles/Theme.uss</c> après le passage au paquet MRKit).
        /// </summary>
        /// <summary>Les imports cassés de toutes les feuilles de style vues par la scène et le thème de la fiche.</summary>
        public static List<string> BrokenStyles(ExperienceDefinition def, string scenePath)
        {
            var paths = AssetDatabase.GetDependencies(scenePath, true).ToList();
            if (def != null && def.Theme != null && AssetDatabase.GetAssetPath(def.Theme) is { Length: > 0 } themePath)
                paths.AddRange(AssetDatabase.GetDependencies(themePath, true));
            return paths.Distinct().Where(p => p.EndsWith(".uss") || p.EndsWith(".tss"))
                .SelectMany(BrokenStyleImports).Distinct().ToList();
        }

        public static List<string> BrokenStyleImports(string stylePath)
        {
            var broken = new List<string>();
            var dir = Path.GetDirectoryName(stylePath)?.Replace('\\', '/') ?? "";
            foreach (System.Text.RegularExpressions.Match m in s_StyleImport.Matches(SafeRead(stylePath)))
            {
                var url = m.Groups[1].Value.Trim();
                if (url.StartsWith("unity-theme://")) continue;
                // « /Packages/... » existe sur le disque mais Unity ne le résout pas (import NULL, thème du Kit perdu en
                // silence, 2026-12-10) : seul « project://database/Packages/... » marche hors de Assets.
                if (url.StartsWith("/") && !url.StartsWith("/Assets/"))
                {
                    broken.Add($"{stylePath} : @import \"{url}\" non résolu par Unity (écrire project://database{url})");
                    continue;
                }
                var target = url;
                const string db = "project://database/";
                if (target.StartsWith(db)) target = "/" + target.Substring(db.Length);   // racine du projet
                var q = target.IndexOfAny(new[] { '?', '#' });
                if (q >= 0) target = target.Substring(0, q);
                target = Uri.UnescapeDataString(target);
                target = target.StartsWith("/") ? target.TrimStart('/') : Path.Combine(dir, target).Replace('\\', '/');
                target = Path.GetFullPath(target).Replace('\\', '/');
                var root = Path.GetFullPath(".").Replace('\\', '/').TrimEnd('/') + "/";
                var relative = target.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? target.Substring(root.Length) : target;
                if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(relative, AssetPathToGUIDOptions.OnlyExistingAssets)))
                    broken.Add($"{stylePath} : @import introuvable « {url} » (thème perdu au casque)");
            }
            return broken;
        }

        static string SafeRead(string path)
        {
            try { return File.Exists(path) && new FileInfo(path).Length < 64 * 1024 * 1024 ? File.ReadAllText(path) : ""; }
            catch (IOException) { return ""; }
        }

        /// <summary>Le garde-fou seul, pour la fenêtre ou la CLI : « OK … » ou la liste de ce qui manquerait au casque.</summary>
        public static string Check(string id)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            var scene = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scene) || !File.Exists(scene)) return $"ERREUR scène de {id} introuvable.";
            var problems = CheckDependencies(def.Id, scene);
            return problems.Count == 0
                ? $"OK {def.Id} : aucune dépendance manquante pour le Hub."
                : $"ERREUR {def.Id} : {problems.Count} dépendance(s) que le casque n'aurait pas\n  - " + string.Join("\n  - ", problems.Take(30));
        }

        /// <summary>Cible Unity d'un support.</summary>
        public static BuildTarget TargetOf(XpPlatform platform) => platform switch
        {
            XpPlatform.Headset => BuildTarget.Android,
            XpPlatform.Desktop => BuildTarget.StandaloneWindows64,
            XpPlatform.Web => BuildTarget.WebGL,
            XpPlatform.Phone => BuildTarget.Android,   // mêmes données Android que le casque
            _ => throw new ArgumentException("un seul support attendu : " + platform, nameof(platform)),
        };

        /// <summary>
        /// Android sert le casque et le téléphone (mêmes données) : une XP qui ne vise que le téléphone est contrôlée et
        /// publiée pour lui.
        /// </summary>
        public static XpPlatform AndroidSupportOf(ExperienceDefinition def, XpPlatform support)
        {
            if (support != XpPlatform.Headset || def == null) return support;
            var targets = XpModules.TargetPlatforms(def);
            return (targets & XpPlatform.Headset) == 0 && (targets & XpPlatform.Phone) != 0 ? XpPlatform.Phone : support;
        }

        /// <summary>Support d'une cible Unity ; <see cref="XpPlatform.None"/> si aucun.</summary>
        public static XpPlatform PlatformOf(BuildTarget target) => target switch
        {
            BuildTarget.Android => XpPlatform.Headset,
            BuildTarget.StandaloneWindows64 => XpPlatform.Desktop,
            BuildTarget.WebGL => XpPlatform.Web,
            _ => XpPlatform.None,
        };

        /// <summary>Pourquoi l'XP ne peut pas être publiée pour <paramref name="support"/> ; null si elle le peut.</summary>
        public static string SupportProblem(ExperienceDefinition def, XpPlatform support)
        {
            var targets = XpModules.TargetPlatforms(def);
            if ((targets & support) == 0)
                return $"la fiche ne vise pas le support {PlatformSupport.Label(support)} (supports : {targets} ; XpCli.SetPlatforms)";
            var blocked = XpModules.Supports(def).Where(s => s.Platform == support && s.Level == SupportLevel.Unsupported).ToList();
            return blocked.Count == 0 ? null
                : $"injouable sur {PlatformSupport.Label(support)} : " + string.Join(" ; ", blocked.Select(b => $"{b.ModuleId} exige {b.MissingRequired}"));
        }

        /// <summary>
        /// Publie l'XP pour chacun des supports visés par sa fiche, avec un seul numéro de données, en basculant la cible
        /// Unity entre deux (rechargement de domaine : la suite reprend seule, <see cref="XpDataPublishQueue"/>), puis
        /// revient à la cible de départ. À lancer avec <c>unity command eval --detach</c> ; résultat :
        /// <see cref="XpDataPublishQueue.Status"/>.
        /// </summary>
        public static string PublishEverywhere(string id) => XpDataPublishQueue.Begin(id);

        /// <summary>Publie, l'une après l'autre, toutes les XP en livraison « Données ».</summary>
        public static string PublishAll()
        {
            var active = PlatformOf(EditorUserBuildSettings.activeBuildTarget);
            var ids = DataXps().Where(d => (XpModules.TargetPlatforms(d) & (active == XpPlatform.Headset ? active | XpPlatform.Phone : active)) != 0).Select(d => d.Id).ToList();
            if (ids.Count == 0) return "ERREUR aucune XP en livraison « Bibliothèque du Hub ».";
            var lines = ids.Select(i => Publish(i)).ToList();
            var failed = lines.Count(l => !l.StartsWith("OK"));
            return (failed == 0 ? $"OK {ids.Count} XP publiées" : $"ERREUR {failed}/{ids.Count} publication(s) ratée(s)") + "\n" + string.Join("\n", lines);
        }

        /// <summary>Restes de l'ancienne publication commune (un seul catalogue à la racine) : retirés.</summary>
        static void RemoveSharedLayout(string root)
        {
            foreach (var file in Directory.GetFiles(root))
                if (Path.GetFileName(file) != XpData.ManifestFile) File.Delete(file);
        }

        /// <summary>Profil « MRKit-Data » : construit dans <c>Builds/XpData/[BuildTarget]/&lt;Id&gt;</c>, charge depuis <c>XpData.BaseUrl</c>.</summary>
        static string EnsureProfile(AddressableAssetSettings settings, string id)
        {
            var profiles = settings.profileSettings;
            var build = $"{XpBuild.BuildsFolder}/XpData/[BuildTarget]/{id}";
            var load = "{Evaveo.MRKit.Flow.XpData.BaseUrl}/[BuildTarget]/" + id;
            if (!profiles.GetVariableNames().Contains(k_BuildVar)) profiles.CreateValue(k_BuildVar, build);
            if (!profiles.GetVariableNames().Contains(k_LoadVar)) profiles.CreateValue(k_LoadVar, load);
            var profile = profiles.GetProfileId(k_Profile);
            if (string.IsNullOrEmpty(profile)) profile = profiles.AddProfile(k_Profile, settings.activeProfileId);
            profiles.SetValue(profile, k_BuildVar, build);
            profiles.SetValue(profile, k_LoadVar, load);
            return profile;
        }

        /// <summary>Prefab de la bibliothèque posée sur la table par l'APK unique.</summary>
        public const string LibraryPanelPrefab = MRKitPaths.Root + "/Runtime/Core/UI/Prefabs/PF_MRLibraryPanel.prefab";

        /// <summary>
        /// Crée la fiche de l'APK unique <paramref name="id"/> : une XP du Kit (gabarit, plateau, placement sur la table)
        /// dont le contenu est <see cref="XpLibraryContent"/> (bibliothèque posée sur la table scannée), sans réseau ni
        /// colocalisation, livraison « APK unique » vers <paramref name="dataUrl"/>. Recompile : en CLI, <c>--detach</c>.
        /// </summary>
        public static string CreateHost(string id, string dataUrl)
        {
            if (string.IsNullOrWhiteSpace(dataUrl)) return "ERREUR adresse des données requise (ex. http://serveur:8091).";
            var panel = AssetDatabase.LoadAssetAtPath<GameObject>(LibraryPanelPrefab);
            if (panel == null) return $"ERREUR prefab {LibraryPanelPrefab} absent.";
            var created = XpCatalog.Create(id);
            if (!created.StartsWith("OK")) return created;

            // Contenu : la bibliothèque du Kit (XpLibraryContent) à la place de l'XpContent générique.
            var def = XpCatalog.FindDefinition(id);
            var scenePath = XpCatalog.ScenePathOf(def);
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath);
            var bootstrap = UnityEngine.Object.FindFirstObjectByType<XpBootstrap>(FindObjectsInactive.Include);
            if (bootstrap == null) return $"ERREUR aucun XpBootstrap dans {scenePath}.";
            if (bootstrap.GetComponent<XpContent>() is { } generic) UnityEngine.Object.DestroyImmediate(generic);
            var content = bootstrap.GetComponent<XpLibraryContent>() ?? bootstrap.gameObject.AddComponent<XpLibraryContent>();
            var contentSo = new SerializedObject(content);
            contentSo.FindProperty("m_PanelPrefab").objectReferenceValue = panel;
            contentSo.ApplyModifiedPropertiesWithoutUndo();
            var bootSo = new SerializedObject(bootstrap);
            bootSo.FindProperty("m_Content").objectReferenceValue = content;
            bootSo.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);

            // Solo : ni réseau ni colocalisation ; la table reste (la bibliothèque s'y pose).
            StripBoardVisuals(XpCatalog.FindDefinition(id));
            XpCli.RemoveModule(id, "Colocation");
            XpCli.RemoveModule(id, "Net");
            def = XpCatalog.FindDefinition(id);
            if (def.Studio() == null) return $"ERREUR fiche {id} sans module Studio : l'ajouter puis XpBuild.SetDelivery(\"{id}\", \"Host\", url).";
            def.Studio().SetDelivery(XpDelivery.Host, dataUrl.Trim().TrimEnd('/'));
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssetIfDirty(def);
            return $"OK APK unique {id} : fiche {AssetDatabase.GetAssetPath(def)}, scène {scenePath} (bibliothèque sur la table), données {def.Studio().DataUrl}. " +
                   "Poser nom / paquet / icône / description sur la fiche, puis la builder comme une XP.";
        }

        const string k_PanelSettings = MRKitPaths.Root + "/Runtime/Core/UI/MRPanelSettings.asset";

        /// <summary>
        /// Shaders d'UI Toolkit (cartes, texte SDF / bitmap, effets) des panneaux du Kit dans les « Always Included
        /// Shaders » du projet : le joueur les garde avec toutes leurs variantes, et les bundles des XP en données les
        /// prennent dans l'APK au lieu d'en emporter une copie réduite aux variantes vues au build. Sans ça, le texte
        /// des panneaux d'une XP téléchargée ne s'affichait pas (cartes vides, touches sans étiquette, Hub 2026-12-03).
        /// N'ajoute que ce qui manque ; rend le nombre de shaders ajoutés.
        /// </summary>
        public static int EnsureUiShadersAlwaysIncluded()
        {
            var panel = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(k_PanelSettings);
            if (panel == null) return 0;
            var wanted = new List<Shader>();
            var it = new SerializedObject(panel).GetIterator();
            while (it.Next(true))   // champs cachés compris : les shaders du PanelSettings ne sont pas visibles
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue is Shader shader && !wanted.Contains(shader))
                    wanted.Add(shader);

            var graphics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault();
            if (graphics == null) return 0;
            var so = new SerializedObject(graphics);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            var present = new HashSet<UnityEngine.Object>();
            for (var i = 0; i < list.arraySize; i++) present.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
            var added = 0;
            foreach (var shader in wanted.Where(s => !present.Contains(s)))
            {
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                added++;
            }
            if (added > 0)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                Debug.Log($"[XpData] {added} shader(s) UI Toolkit ajouté(s) aux Always Included Shaders : {string.Join(", ", wanted.Select(s => s.name))}.");
            }
            return added;
        }

        /// <summary>
        /// Le plateau de l'APK unique ne sert que d'ancre (la bibliothèque s'y pose) : ses visuels hérités du gabarit
        /// (dessus de table, cylindres) sont retirés de SON prefab. Rend le nombre d'objets retirés.
        /// </summary>
        public static int StripBoardVisuals(ExperienceDefinition def)
        {
            if (def == null || def.Board == null) return 0;
            var path = AssetDatabase.GetAssetPath(def.Board);
            if (string.IsNullOrEmpty(path) || !path.StartsWith(XpCatalog.Root)) return 0;   // jamais un prefab partagé
            var root = UnityEditor.PrefabUtility.LoadPrefabContents(path);
            try
            {
                var removed = 0;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null || renderer.gameObject == root) continue;
                    UnityEngine.Object.DestroyImmediate(renderer.gameObject);
                    removed++;
                }
                if (removed > 0) UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, path);
                return removed;
            }
            finally
            {
                UnityEditor.PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Vignette en png, réduite à <paramref name="maxWidth"/> (passe par le GPU : marche sans « Read/Write »).</summary>
        static byte[] EncodePng(Texture2D source, int maxWidth)
        {
            var width = Mathf.Min(maxWidth, source.width);
            var height = Mathf.Max(1, Mathf.RoundToInt(source.height * (width / (float)source.width)));
            var rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                copy.Apply();
                var png = copy.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(copy);
                return png;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>Groupe de l'XP avec sa scène, chargé depuis l'adresse des données ; hors des builds d'APK.</summary>
        static AddressableAssetGroup EnsureGroup(AddressableAssetSettings settings, ExperienceDefinition def)
        {
            var name = GroupName(def.Id);
            var group = settings.FindGroup(name) ?? settings.CreateGroup(name, false, false, true, null,
                typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            var schema = group.GetSchema<BundledAssetGroupSchema>() ?? group.AddSchema<BundledAssetGroupSchema>();
            schema.BuildPath.SetVariableByName(settings, k_BuildVar);
            schema.LoadPath.SetVariableByName(settings, k_LoadVar);
            schema.IncludeInBuild = false;
            schema.UseAssetBundleCache = true;
            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;
            EditorUtility.SetDirty(schema);

            var guid = AssetDatabase.AssetPathToGUID(XpCatalog.ScenePathOf(def));
            var entry = settings.CreateOrMoveEntry(guid, group, false, false);
            entry.address = SceneAddress(def.Id);
            MoveLocalizationTables(settings, def.Id, group);
            EditorUtility.SetDirty(group);
            return group;
        }

        /// <summary>« » ou l'alerte des scripts écrits hors du Kit dont l'XP dépend (chacun oblige à rebuilder le Hub).</summary>
        public static string OwnCodeWarning(IEnumerable<string> layout)
        {
            var own = TypeLayouts.OwnCode(layout ?? Enumerable.Empty<string>());
            return own.Count == 0 ? "" :
                $"\nATTENTION {own.Count} script(s) hors du Kit : chaque changement oblige à rebuilder le Hub (les passer dans le Kit) :\n  " +
                string.Join("\n  ", own);
        }

        /// <summary>
        /// Tables de langues de l'XP (tables + données partagées sous son dossier) rangées dans son groupe :
        /// elles voyagent avec ses données, un texte changé ne demande qu'une republication (pas de rebuild du Hub).
        /// Adresses et labels gardés ; Localization respecte les groupes choisis. Les locales restent dans le Hub.
        /// </summary>
        public static int MoveLocalizationTables(AddressableAssetSettings settings, string id, AddressableAssetGroup group)
        {
            var prefix = $"{XpCatalog.Root}/{id}/";
            var moved = 0;
            foreach (var g in settings.groups.ToList())
            {
                if (g == null || g == group) continue;
                foreach (var e in g.entries.ToList())
                {
                    if (!e.AssetPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var type = AssetDatabase.GetMainAssetTypeAtPath(e.AssetPath);
                    if (!IsLocalizationTable(type)) continue;
                    settings.MoveEntry(e, group, false, false);
                    moved++;
                }
            }
            return moved;
        }

        // Par nom : le paquet ne dépend pas de com.unity.localization.
        static bool IsLocalizationTable(Type type)
        {
            for (var t = type; t != null; t = t.BaseType)
                if (t.FullName is "UnityEngine.Localization.Tables.LocalizationTable" or "UnityEngine.Localization.Tables.SharedTableData")
                    return true;
            return false;
        }

        // ── Empreintes du code ───────────────────────────────────────────────

        /// <summary>Empreinte du code dont dépend l'XP : sources runtime communes + celles de son dossier.</summary>
        public static string CodeStamp(string id) => Hash(CommonSources().Concat(XpSources(id)));

        // Liste des scripts communs gardée jusqu'au prochain changement de script (StampCacheInvalidator) : la refaire
        // (tout Assets) pour chaque XP rendait l'onglet Hubs lent (~0,4 s par XP, 2026-12-16).
        static List<string> s_CommonSources;

        static IEnumerable<string> CommonSources() => s_CommonSources ??= ScanCommonSources().ToList();

        internal static void ForgetSourceList() => s_CommonSources = null;

        static IEnumerable<string> ScanCommonSources()
        {
            var xpRoot = Path.GetFullPath(XpCatalog.Root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return RuntimeSources("Assets").Where(p => !Path.GetFullPath(p).StartsWith(xpRoot, StringComparison.OrdinalIgnoreCase))
                .Concat(RuntimeSources(MRKitPaths.Root))
                .Where(p => !s_HubOnly.Contains(Path.GetFileName(p)));
        }

        // Code propre au Hub (bibliothèque) : aucune XP ne s'en sert. Le retoucher ne doit pas obliger à republier les XP.
        static readonly HashSet<string> s_HubOnly = new(StringComparer.OrdinalIgnoreCase)
            { "XpLibraryContent.cs", "MRLibraryPanel.cs", "XpData.cs" };

        static IEnumerable<string> XpSources(string id) => RuntimeSources($"{XpCatalog.Root}/{id}");

        static IEnumerable<string> RuntimeSources(string root)
        {
            if (!Directory.Exists(root)) return Enumerable.Empty<string>();
            return Directory.GetFiles(root, "*.*", SearchOption.AllDirectories)
                .Where(p => p.EndsWith(".cs") || p.EndsWith(".asmdef") || p.EndsWith(".asmref"))
                .Select(p => p.Replace('\\', '/'))
                .Where(p => !p.Contains("/Editor/") && !p.Contains("/Tests/") && !p.Contains("~/") && !p.Contains(k_Generated));
        }

        static string Hash(IEnumerable<string> files)
        {
            using var sha = SHA1.Create();
            foreach (var file in files.Distinct().OrderBy(p => p, StringComparer.Ordinal))
            {
                var bytes = StampBytes(file);
                sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "").Substring(0, 16).ToLowerInvariant();
        }

        // Octets hachés d'un fichier, relus seulement si sa date ou sa taille change.
        static readonly Dictionary<string, (long time, long length, byte[] bytes)> s_StampBytes = new();

        static byte[] StampBytes(string file)
        {
            var info = new FileInfo(file);
            var time = info.LastWriteTimeUtc.Ticks;
            if (s_StampBytes.TryGetValue(file, out var c) && c.time == time && c.length == info.Length) return c.bytes;
            // Fins de ligne normalisées : un checkout Windows / Linux donne la même empreinte.
            var bytes = Encoding.UTF8.GetBytes(file + "\n" + File.ReadAllText(file).Replace("\r\n", "\n"));
            s_StampBytes[file] = (time, info.Length, bytes);
            return bytes;
        }

        // ── Build de l'APK unique ────────────────────────────────────────────

        /// <summary>
        /// Le temps du build de l'APK unique : écrit les empreintes des XP en données (ressource lue par le lanceur),
        /// un <c>link.xml</c> qui garde leur code et celui du paquet (utilisés seulement par les bundles, le linker les
        /// retirerait), et coupe le retrait du code moteur. Tout est défait à <see cref="IDisposable.Dispose"/>.
        /// </summary>
        public static IDisposable PrepareHostBuild(string dataUrl, out string report) => new HostBuild(dataUrl, out report);

        sealed class HostBuild : IDisposable
        {
            readonly bool m_StripEngine;
            readonly ManagedStrippingLevel m_Stripping;
            readonly InsecureHttpOption m_Http;

            public HostBuild(string dataUrl, out string report)
            {
                EnsureUiShadersAlwaysIncluded();
                var xps = DataXps();
                // Variante avec XP embarquées : téléchargées et contrôlées avant toute écriture (une erreur arrête le build).
                XpDataEmbedding.Clear();
                var embedded = XpDataEmbedding.Fetch(dataUrl);
                Directory.CreateDirectory($"{k_Generated}/Resources");
                XpDataEmbedding.Write(embedded, $"{k_Generated}/Resources");
                File.WriteAllText($"{k_Generated}/Resources/{XpData.StampsResource}.txt",
                    string.Join("\n", xps.Select(d => $"{d.Id}={CodeStamp(d.Id)}")), new UTF8Encoding(false));
                // Contrat du code de l'APK (types sérialisables et leurs champs) : une XP publiée plus tard, ou passée en
                // livraison « Bibliothèque » après ce build, reste ouvrable tant que ses types existent ici à l'identique.
                File.WriteAllText($"{k_Generated}/Resources/{XpData.LayoutsResource}.txt",
                    string.Join("\n", TypeLayouts.ForProject()), new UTF8Encoding(false));

                var assemblies = xps.SelectMany(d => RuntimeAssemblies($"{XpCatalog.Root}/{d.Id}"))
                    .Concat(RuntimeAssemblies(MRKitPaths.Root)).Distinct().OrderBy(a => a).ToList();
                File.WriteAllText($"{k_Generated}/link.xml",
                    "<linker>\n" + string.Concat(assemblies.Select(a => $"  <assembly fullname=\"{a}\" preserve=\"all\"/>\n")) + "</linker>\n",
                    new UTF8Encoding(false));
                AssetDatabase.Refresh();

                m_StripEngine = PlayerSettings.stripEngineCode;
                m_Stripping = PlayerSettings.GetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Android);
                PlayerSettings.stripEngineCode = false;
                // Données servies en http:// (réseau local) : Android refuse le HTTP en clair sans ce réglage.
                m_Http = PlayerSettings.insecureHttpOption;
                if (dataUrl != null && dataUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                    PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
                PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);
                report = $"APK unique : {xps.Count} XP en données ({string.Join(", ", xps.Select(d => d.Id))}), {assemblies.Count} assemblies gardées" +
                         (embedded.xps.Count > 0 ? $", embarquées : {string.Join(", ", embedded.xps.Select(x => $"{x.id} d{x.version}"))}" : "");
                Debug.Log($"[XpBuild] {report}.");
            }

            public void Dispose()
            {
                PlayerSettings.stripEngineCode = m_StripEngine;
                PlayerSettings.insecureHttpOption = m_Http;
                PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Android, m_Stripping);
                AssetDatabase.DeleteAsset(k_Generated);
                XpDataEmbedding.Clear();
            }
        }

        /// <summary>Noms des assemblies runtime (asmdef hors Editor / Tests, non réservées à l'Editor) sous <paramref name="root"/>.</summary>
        static IEnumerable<string> RuntimeAssemblies(string root)
        {
            foreach (var path in RuntimeSources(root).Where(p => p.EndsWith(".asmdef")))
            {
                var json = JsonUtility.FromJson<AsmdefHeader>(File.ReadAllText(path));
                if (json == null || string.IsNullOrEmpty(json.name)) continue;
                if (json.includePlatforms != null && json.includePlatforms.Length == 1 && json.includePlatforms[0] == "Editor") continue;
                yield return json.name;
            }
        }

        [Serializable]
        sealed class AsmdefHeader
        {
            public string name;
            public string[] includePlatforms;
        }
    }

    /// <summary>Un script ajouté, supprimé ou déplacé : la liste des scripts communs de l'empreinte est à reprendre.</summary>
    sealed class StampCacheInvalidator : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            static bool Code(string p) => p.EndsWith(".cs") || p.EndsWith(".asmdef") || p.EndsWith(".asmref");
            if (imported.Any(Code) || deleted.Any(Code) || moved.Any(Code) || movedFrom.Any(Code))
                XpDataPublisher.ForgetSourceList();
        }
    }
}
