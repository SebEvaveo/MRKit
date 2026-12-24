using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Build Android d'une XP : applique le nom, l'identifiant, l'icône, la version et la scène de la fiche le temps
    /// du build, puis restaure tout (succès ou échec). Installation et lancement sur casque par adb.
    /// </summary>
    public static partial class XpBuild
    {
        /// <summary>Vrai si le dernier appel a appliqué les réglages de la fiche (pour les tests).</summary>
        internal static bool LastBuildAppliedSettings;

        /// <summary>Dossier des APK, à la racine du projet (hors Assets).</summary>
        public const string BuildsFolder = "Builds";

        /// <summary>Chemin par défaut de l'APK d'une XP : <c>Builds/&lt;Id&gt;/&lt;Id&gt;-&lt;version&gt;.apk</c>.</summary>
        public static string DefaultApkPath(string id, string version) => DefaultApkPath(id, version, false);

        /// <summary>Chemin par défaut, VR complète : <c>Builds/&lt;Id&gt;/&lt;Id&gt;-VR-&lt;version&gt;.apk</c>.</summary>
        public static string DefaultApkPath(string id, string version, bool vr) =>
            DefaultApkPath(id, version, vr, Core.Modules.XrHeadset.Quest);

        /// <summary>Chemin par défaut selon le casque : PICO ajoute <c>-Pico</c> (<c>&lt;Id&gt;-Pico-&lt;version&gt;.apk</c>), Quest inchangé.</summary>
        public static string DefaultApkPath(string id, string version, bool vr, Core.Modules.XrHeadset headset)
        {
            var tag = (headset == Core.Modules.XrHeadset.Pico ? "-Pico" : "") + (vr ? "-VR" : "");
            return Path.Combine(BuildsFolder, id, $"{id}{tag}-{version}.apk").Replace('\\', '/');
        }

        /// <summary>Scène Kit du build VR complète (<c>Evaveo.MRKit.VR.VrShell</c>), chargée avant celle de l'XP.</summary>
        public const string VrShellScene = "Packages/com.evaveo.mrkit/Runtime/Modules/VR/VRShell.unity";

        /// <summary>Scènes du build : celle de l'XP seule (MR), ou le shell VR puis celle de l'XP (index 1).</summary>
        public static string[] BuildScenes(string xpScene, bool vr) =>
            vr ? new[] { VrShellScene, xpScene } : new[] { xpScene };

        /// <summary>
        /// Serveur de build : aligne la fiche sur la dernière version buildée par le serveur (son workspace est
        /// remis à zéro à chaque build, la fiche archivée y est donc en retard). Ne recule jamais : si la fiche
        /// est déjà plus loin (build local archivé), elle est gardée. Le build qui suit incrémente comme d'habitude.
        /// </summary>
        public static string SetServerVersion(string id, string version, int code)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            if (def.StudioRead().VersionCode >= code) return $"OK fiche {id} déjà en v{def.StudioRead().AppVersion} (code {def.StudioRead().VersionCode}), conservée.";
            def.Studio().SetVersion(version, code);
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssetIfDirty(def);
            return $"OK fiche {id} alignée sur v{version} (code {code}).";
        }

        /// <summary>Dernier APK produit pour cette XP et le casque de sa fiche (vide si aucun).</summary>
        public static string LastApk(string id) => LastApk(id, HeadsetOf(XpCatalog.FindDefinition(id)));

        /// <summary>Dernier APK produit pour cette XP et ce casque (vide si aucun).</summary>
        public static string LastApk(string id, Core.Modules.XrHeadset headset)
        {
            var path = EditorPrefs.GetString(LastApkKey(id, headset), "");
            return File.Exists(path) ? path : "";
        }

        // Quest garde l'ancienne clé : les APK déjà buildés restent retrouvés.
        static string LastApkKey(string id, Core.Modules.XrHeadset headset) =>
            headset == Core.Modules.XrHeadset.Quest ? $"GodMode.XpBuild.LastApk.{id}" : $"GodMode.XpBuild.LastApk.{id}.{headset}";

        static Core.Modules.XrHeadset HeadsetOf(Core.ExperienceDefinition def) =>
            def != null && def.StudioRead() != null ? def.StudioRead().Headset : Core.Modules.XrHeadset.Quest;

        /// <summary>Pose le casque visé par la fiche : Quest ou Pico (un APK par casque).</summary>
        public static string SetHeadset(string id, string headset)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            if (!Enum.TryParse<Core.Modules.XrHeadset>(headset, true, out var value)) return $"ERREUR casque \"{headset}\" : Quest ou Pico.";
            def.Studio().SetHeadset(value);
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssetIfDirty(def);
            return $"OK {id} buildé pour {value}.";
        }

        public static string Build(string id, string outputApk) => Build(id, outputApk, false, false);

        /// <summary>Build sans chemin : APK rangé dans <see cref="DefaultApkPath"/>.</summary>
        public static string BuildDefault(string id) => Build(id, null, false, false);

        /// <summary>
        /// APK pour <paramref name="headset"/> (Quest et PICO ont chacun leur APK), quel que soit le casque de la fiche :
        /// la fiche est posée sur ce casque le temps du build, puis remise. Options du build : celles de la fenêtre (VR).
        /// </summary>
        public static string BuildFor(string id, Core.Modules.XrHeadset headset)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            var previous = def.StudioRead().Headset;
            def.Studio().SetHeadset(headset);
            try
            {
                return Build(id, null, false, false, XpBuildOptions.Vr);
            }
            finally
            {
                def = XpCatalog.FindDefinition(id);   // le build a pu recharger la fiche
                if (def != null && def.Studio() != null)
                {
                    def.Studio().SetHeadset(previous);
                    EditorUtility.SetDirty(def);
                    AssetDatabase.SaveAssetIfDirty(def);
                }
            }
        }

        /// <summary>
        /// Variante de l'APK unique avec des XP déjà dedans (« Id1,Id2 »), prises sur le serveur de données telles que
        /// publiées : jouables dès l'installation, sans réseau. Les autres restent à télécharger, et une publication plus
        /// récente d'une XP embarquée aussi. APK <c>&lt;Id&gt;[-Pico]-Embarque-&lt;version&gt;.apk</c>, même paquet que le Hub.
        /// </summary>
        /// <param name="local">Vrai : prend les XP publiées sur ce PC (<c>Builds/XpData</c>) au lieu du serveur de données
        /// (serveur éteint, essai avant mise en ligne). Le Hub garde l'adresse du serveur pour les suivantes.</param>
        public static string BuildHubWith(string id, Core.Modules.XrHeadset headset, string xps, bool local = false)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            if (def.StudioRead().Delivery != Core.Modules.XpDelivery.Host) return $"ERREUR {id} n'est pas un APK unique (Hub).";
            var ids = (xps ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToArray();
            if (ids.Length == 0) return "ERREUR aucune XP à embarquer (ex. \"Egypte,Rome\").";
            XpDataEmbedding.Requested = ids;
            XpDataEmbedding.Source = local ? new Uri(Path.GetFullPath(XpDataPublisher.OutputRoot)).AbsoluteUri : null;
            try { return BuildFor(id, headset); }
            finally { XpDataEmbedding.Requested = null; XpDataEmbedding.Source = null; }
        }

        /// <summary>Pourquoi l'XP ne peut pas avoir d'APK pour ce casque (null si elle peut).</summary>
        public static string HeadsetProblem(Core.ExperienceDefinition def, Core.Modules.XrHeadset headset) =>
            headset == Core.Modules.XrHeadset.Pico && def != null && !def.Modules.Any(m => m != null && m.Enabled && m.ModuleId == "Platform.Pico")
                ? "module Platform.Pico absent de la fiche"
                : null;

        /// <summary>Build, installation sur tous les casques branchés et lancement.</summary>
        public static string BuildAndRun(string id) => Build(id, null, true, false);

        /// <param name="outputApk">Null = <see cref="DefaultApkPath"/> avec la version qui sera buildée.</param>
        /// <param name="run">Installer et lancer sur tous les casques autorisés après un build réussi.</param>
        public static string Build(string id, string outputApk, bool run, bool development) =>
            Build(id, outputApk, run, development, false);

        /// <summary>Build VR complète (shell <see cref="VrShellScene"/> + scène de l'XP), APK <c>&lt;Id&gt;-VR-&lt;version&gt;.apk</c>.</summary>
        public static string BuildVr(string id) => Build(id, null, false, false, true);

        /// <summary>Build VR complète, installation sur tous les casques et lancement.</summary>
        public static string BuildAndRunVr(string id) => Build(id, null, true, false, true);

        /// <param name="vr">VR complète : shell VR en scène 0, pas de passthrough ni de scan, APK suffixé « -VR ».</param>
        public static string Build(string id, string outputApk, bool run, bool development, bool vr)
        {
            // Installation après la restauration des PlayerSettings : elle ne dépend que de l'APK et de la fiche.
            var result = BuildCore(id, outputApk, run, development, vr, out var apk);
            return apk == null ? result : $"{result}\n{Install(id, apk)}";
        }

        static string BuildCore(string id, string outputApk, bool run, bool development, bool vr, out string installAfter)
        {
            installAfter = null;
            LastBuildAppliedSettings = false;
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (!def.Validate(out var error)) return $"ERREUR fiche {id} invalide : {error}";
            def.UpgradeModules();
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            var scenePath = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) return $"ERREUR scène de {id} introuvable.";
            if (BuildChecks.BlockingModuleProblems(id) is { } blocked) return $"ERREUR {id} : contrôle bloquant\n  - {blocked}";
            if (XpDataPublisher.BrokenStyles(def, scenePath) is { Count: > 0 } brokenStyles)
                return $"ERREUR {id} : thème cassé\n  - " + string.Join("\n  - ", brokenStyles);
            if (vr &&!File.Exists(VrShellScene)) return $"ERREUR scène {VrShellScene} absente.";
            // XP embarquées depuis ce PC : le Hub n'est pas vide sans serveur, une adresse muette n'est qu'un avertissement.
            var serverSilent = "";
            if (def.StudioRead().Delivery == Core.Modules.XpDelivery.Host && DataUrlProblem(def.StudioRead().DataUrl) is { } dataProblem)
            {
                if (XpDataEmbedding.Source == null || string.IsNullOrWhiteSpace(def.StudioRead().DataUrl)) return $"ERREUR {id} : {dataProblem}";
                serverSilent = $" ATTENTION {def.StudioRead().DataUrl} ne répond pas : seules les XP embarquées sont jouables d'ici là.";
            }
            var headset = def.StudioRead().Headset;
            if (headset == Core.Modules.XrHeadset.Pico && !def.Modules.Any(m => m != null && m.Enabled && m.ModuleId == "Platform.Pico"))
                return $"ERREUR fiche {id} pour PICO sans le module Platform.Pico (scan de pièce, autorisation SPATIAL_DATA) : XpCli.AddModule(\"{id}\", \"Platform.Pico\").";
            // Features OpenXR du casque visé, remises dans le finally (un APK = un chargeur OpenXR).
            var xrSwitch = XrHeadsetSwitch.Apply(headset, out var switchError);
            if (xrSwitch == null) return $"ERREUR build {headset} : {switchError}.";
            try
            {
            // Garde-fou : un APK MR sans session AR ni passthrough Meta démarre sans réalité mixte (2026-12-03 : réglages
            // OpenXR écrasés par un fichier neuf, tout coupé, le Hub tournait sans passthrough).
            if (!vr && MissingMrFeatures(headset) is { Length: > 0 } missing)
                return $"ERREUR réglages OpenXR Android : {missing} désactivé(s) (Project Settings > XR Plug-in Management > OpenXR > Android). " +
                       "Sans eux, pas de passthrough ni de session AR : build refusé.";
            var buildScenes = BuildScenes(scenePath, vr);

            // Le numéro buildé est le suivant ; il n'est écrit dans la fiche qu'une fois le build réussi.
            var version = def.StudioRead().AutoIncrement ? Core.Modules.BuildConfig.NextVersion(def.StudioRead().AppVersion) : def.StudioRead().AppVersion;
            var code = def.StudioRead().AutoIncrement ? def.StudioRead().VersionCode + 1 : def.StudioRead().VersionCode;
            // Casque branché avec une version égale ou plus récente : Android refuserait l'installation (downgrade).
            // On monte au-dessus de la plus haute version installée ; la fiche n'est écrite qu'au build réussi.
            var bumped = false;
            var highest = HighestInstalled(PackageOf(def));
            if (highest.Code >= code)
            {
                version = Core.Modules.BuildConfig.NextVersion(string.IsNullOrEmpty(highest.Name) ? def.StudioRead().AppVersion : highest.Name);
                code = highest.Code + 1;
                bumped = true;
                UnityEngine.Debug.Log($"[XpBuild] {id} : casque en v{highest.Name} (code {highest.Code}) ≥ fiche, build mis à niveau en v{version} (code {code}).");
            }
            outputApk ??= XpDataEmbedding.Requested == null
                ? DefaultApkPath(id, version, vr, headset)
                : DefaultApkPath(id, $"Embarque-{version}", vr, headset);

            var productName = PlayerSettings.productName;
            var appId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            var bundleVersion = PlayerSettings.bundleVersion;
            var bundleCode = PlayerSettings.Android.bundleVersionCode;
            var icons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            var scenes = EditorBuildSettings.scenes;
            var codeGeneration = PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.Android);
            var iconChanged = false;
            // pipeline propre à l'XP (fiche) : posé sur tous les niveaux de qualité et par défaut, pour que le build
            // et le tri des variantes de shaders (ombres douces…) le voient ; restauré dans le finally
            var savedPipelines = SnapshotPipelines();
            var pipelineChanged = false;
            var record = new BuildRecord
            {
                Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Version = version, Code = code,
                ScriptsOnly = XpBuildOptions.ScriptsOnly, FastIl2cpp = XpBuildOptions.FastIl2cpp, Development = development, Vr = vr,
            };
            if (record.ScriptsOnly && !BuildRecord.ScriptsOnlyAllowed(BuildHistory.Load(id), record.FastIl2cpp, development, vr))
                return "ERREUR « Scripts only » refusé : le dernier build réussi n'a pas les mêmes réglages (IL2CPP / development / MR-VR).";
            var clock = Stopwatch.StartNew();
            try
            {
                if (record.FastIl2cpp)
                    PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSize);
                PlayerSettings.productName = string.IsNullOrWhiteSpace(def.StudioRead().ProductName) ? def.Id : def.StudioRead().ProductName;
                if (!string.IsNullOrWhiteSpace(def.StudioRead().PackageId))
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, def.StudioRead().PackageId);
                PlayerSettings.bundleVersion = version;
                PlayerSettings.Android.bundleVersionCode = code;
                if (def.StudioRead().Icon != null)
                {
                    PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { def.StudioRead().Icon }, IconKind.Any);
                    iconChanged = true;
                }
                EditorBuildSettings.scenes = buildScenes.Select(s => new EditorBuildSettingsScene(s, true)).ToArray();
                if (def.RenderPipelineOf() != null)
                {
                    pipelineChanged = true;
                    UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = def.RenderPipelineOf();
                    WriteQualityPipelines(Enumerable.Repeat(def.RenderPipelineOf(), savedPipelines.Length - 1).ToArray());
                }
                LastBuildAppliedSettings = true;

                if (string.IsNullOrWhiteSpace(outputApk) || !outputApk.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                    return $"ERREUR chemin de sortie \"{outputApk}\" invalide (fichier .apk attendu).";
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                    return "ERREUR la cible active n'est pas Android.";
                var dir = Path.GetDirectoryName(Path.GetFullPath(outputApk));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var options = BuildOptions.None;
                if (development) options |= BuildOptions.Development;
                if (record.ScriptsOnly) options |= BuildOptions.BuildScriptsOnly;
                BuildReport report;
                // APK unique : empreintes et code des XP en données (défaits à la sortie).
                using (def.StudioRead().Delivery == Core.Modules.XpDelivery.Host ? XpDataPublisher.PrepareHostBuild(def.StudioRead().DataUrl, out _) : null)
                // Vidéos Addressables / StreamingAssets des autres XP : hors de cet APK (restaurés à la sortie).
                using (new XpBuildContentFilter(id, def.StudioRead().Delivery == Core.Modules.XpDelivery.Host
                           ? XpDataPublisher.DataXps().Select(d => d.Id).ToList() : null))
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = buildScenes,
                        locationPathName = outputApk,
                        target = BuildTarget.Android,
                        targetGroup = BuildTargetGroup.Android,
                        options = options,
                    });
                if (report.summary.result != BuildResult.Succeeded)
                    return record.Message = $"ERREUR build {report.summary.result} ({report.summary.totalErrors} erreur(s)), version {version} non consommée.";
                record.Success = true;
                record.ApkBytes = File.Exists(outputApk) ? new FileInfo(outputApk).Length : (long)report.summary.totalSize;

                // Le build recharge les assets : l'objet lu avant peut être détruit, relire la fiche par son id.
                if (def == null)
                    def = XpCatalog.FindDefinition(id);
                if (def == null)
                    return record.Message = $"ERREUR build réussi ({outputApk}) mais fiche {id} introuvable : version {version} / {code} à reporter à la main.";
                if (def.StudioRead().AutoIncrement || bumped)
                {
                    def.Studio().SetVersion(version, code);
                    EditorUtility.SetDirty(def);
                    AssetDatabase.SaveAssetIfDirty(def);
                }
                EditorPrefs.SetString(LastApkKey(id, headset), Path.GetFullPath(outputApk));
                if (run) installAfter = outputApk;
                return record.Message = $"OK {(headset == Core.Modules.XrHeadset.Pico ? "PICO " : "")}{(vr ? "VR complète " : "")}{outputApk} — v{version} (code {code}), {record.ApkBytes / (1024 * 1024)} Mo.{serverSilent}";
            }
            catch (Exception e)
            {
                return record.Message = $"ERREUR build de {id} : {e.Message}";
            }
            finally
            {
                record.Seconds = Math.Round(clock.Elapsed.TotalSeconds, 1);
                if (LastBuildAppliedSettings)
                    BuildHistory.Append(id, record);
                PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, codeGeneration);
                PlayerSettings.productName = productName;
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, appId);
                PlayerSettings.bundleVersion = bundleVersion;
                PlayerSettings.Android.bundleVersionCode = bundleCode;
                if (iconChanged) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, icons, IconKind.Any);
                EditorBuildSettings.scenes = scenes;
                if (pipelineChanged) RestorePipelines(savedPipelines);
            }
            }
            finally
            {
                xrSwitch.Dispose();
            }
        }

        /// <summary>
        /// Publie les XP en livraison « Données » pour l'APK unique (bundles + catalogue + <c>xps.json</c> dans
        /// <c>Builds/XpData/Android</c>). Sans id : toutes. Bloque l'Editor : en CLI, <c>--detach</c>.
        /// </summary>
        public static string PublishData(string id = null) => XpDataPublisher.Publish(id);

        /// <summary>Crée la fiche et la scène (lanceur) de l'APK unique. Recompile : en CLI, <c>--detach</c>.</summary>
        public static string CreateSingleApk(string id, string dataUrl) => XpDataPublisher.CreateHost(id, dataUrl);

        /// <summary>Empreinte du code dont dépend l'XP (comparée à celle de l'APK unique installé).</summary>
        public static string CodeStamp(string id) => XpCatalog.FindDefinition(id) == null ? $"ERREUR aucune XP \"{id}\"." : $"OK {XpDataPublisher.CodeStamp(id)}";

        /// <summary>Pose le mode de livraison de la fiche : Standalone, Data ou Host (APK unique, avec son adresse de données).</summary>
        public static string SetDelivery(string id, string delivery, string dataUrl = null)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            if (!Enum.TryParse<Core.Modules.XpDelivery>(delivery, true, out var mode)) return $"ERREUR livraison \"{delivery}\" : Standalone, Data ou Host.";
            def.Studio().SetDelivery(mode, dataUrl);
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssetIfDirty(def);
            return $"OK {id} en livraison {mode}{(mode == Core.Modules.XpDelivery.Host ? $" ({def.Studio().DataUrl})" : "")}.";
        }

        /// <summary>Features OpenXR Meta indispensables à un APK MR, désactivées pour Android (vide si tout va bien).</summary>
        internal static string MissingMrFeatures() => MissingMrFeatures(Core.Modules.XrHeadset.Quest);

        /// <summary>Features indispensables à un APK MR pour <paramref name="headset"/>, désactivées pour Android (vide si tout va bien).</summary>
        internal static string MissingMrFeatures(Core.Modules.XrHeadset headset)
        {
            var settings = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings == null) return "réglages OpenXR Android absents";
            if (headset == Core.Modules.XrHeadset.Pico)
            {
                // Session AR (OpenXRExtensions), caméra / passthrough (PassthroughFeature), chargeur PICO (PICOFeature).
                var pico = new[] { "PICOFeature", "OpenXRExtensions", "PassthroughFeature", "PICOSceneCapture" };
                return string.Join(", ", pico.Where(n => !settings.GetFeatures().Any(f => f.enabled && f.GetType().Name == n
                    && f.GetType().Assembly.GetName().Name == "Unity.XR.OpenXR.Features.PICOSupport")));
            }
            var needed = new[] { "MetaQuestFeature", "ARSessionFeature", "ARCameraFeature" };
            var off = needed.Where(n => !settings.GetFeatures().Any(f => f.enabled && f.GetType().Name == n
                && (n == "MetaQuestFeature" || f.GetType().Namespace?.Contains("Meta") == true))).ToArray();
            return string.Join(", ", off);
        }

        /// <summary>Dossier par défaut du build WebGL : <c>Builds/&lt;Id&gt;/WebGL-&lt;version&gt;</c>.</summary>
        public static string DefaultWebGLPath(string id, string version) =>
            Path.Combine(BuildsFolder, id, $"WebGL-{version}").Replace('\\', '/');

        /// <summary>Dernier build WebGL de cette XP (vide si aucun).</summary>
        public static string LastWebGL(string id)
        {
            var path = EditorPrefs.GetString($"GodMode.XpBuild.LastWebGL.{id}", "");
            return Directory.Exists(path) ? path : "";
        }

        /// <summary>
        /// Build WebGL (navigateur, souris) de l'XP : même scène, plateau devant une caméra orbite, points cliquables
        /// (<c>Evaveo.MRKit.Desktop</c>). Bascule la cible sur WebGL le temps du build puis revient sur Android (deux
        /// réimports : long la première fois). Ne consomme pas de version. Bloque l'Editor : en CLI, <c>--detach</c>.
        /// </summary>
        public static string BuildWebGL(string id) => BuildWebGL(id, null);

        /// <summary>Kit scene of the browser variant (<c>Evaveo.MRKit.Desktop.DesktopShell</c>).</summary>
        public const string DesktopShellScene = "Packages/com.evaveo.mrkit/Runtime/Modules/Desktop/DesktopShell.unity";

        /// <summary>
        /// Plays the browser variant of the XP in the Editor, without switching target: opens the Kit's desktop shell
        /// scene and enters Play; the shell loads the XP's scene on top.
        /// </summary>
        const string k_RestoreXrKey = "GodMode.Desktop.RestoreXr";

        // Survives the domain reloads of entering / leaving Play (a closure would not).
        [InitializeOnLoadMethod]
        static void RestoreXrAfterDesktopPlay()
        {
            void Restore()
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || !SessionState.GetBool(k_RestoreXrKey, false)) return;
                SessionState.EraseBool(k_RestoreXrKey);
                var xr = UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
                if (xr != null) xr.InitManagerOnStart = true;
            }
            EditorApplication.delayCall += Restore;
            EditorApplication.playModeStateChanged += change => { if (change == PlayModeStateChange.EnteredEditMode) Restore(); };
        }

        public static string PlayDesktop(string id)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            var scenePath = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) return $"ERREUR scène de {id} introuvable.";
            if (!File.Exists(DesktopShellScene)) return $"ERREUR scène {DesktopShellScene} absente.";
            if (EditorApplication.isPlaying) return "ERREUR déjà en Play.";
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return "ERREUR annulé.";
            EditorPrefs.SetString("GodMode.Desktop.Scene", scenePath);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(DesktopShellScene);
            // No headset in the browser: XR is not started for this Play (restored when back in edit mode, see RestoreXr).
            var xr = UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (xr != null && xr.InitManagerOnStart)
            {
                xr.InitManagerOnStart = false;
                SessionState.SetBool(k_RestoreXrKey, true);
            }
            EditorApplication.EnterPlaymode();
            return $"OK variante navigateur de {id} en Play (scène {DesktopShellScene}). Rouvrir la scène de l'XP après.";
        }

        /// <summary>
        /// Joue la variante VR complète de l'XP dans l'Editor : ouvre le shell VR du Kit et passe en Play ; le shell
        /// charge la scène de l'XP par-dessus (clé EditorPrefs <c>GodMode.VR.Scene</c>). XR reste actif (simulation
        /// ou Link).
        /// </summary>
        public static string PlayVr(string id)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            var scenePath = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) return $"ERREUR scène de {id} introuvable.";
            if (!File.Exists(VrShellScene)) return $"ERREUR scène {VrShellScene} absente.";
            if (EditorApplication.isPlaying) return "ERREUR déjà en Play.";
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return "ERREUR annulé.";
            EditorPrefs.SetString("GodMode.VR.Scene", scenePath);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(VrShellScene);
            EditorApplication.EnterPlaymode();
            return $"OK variante VR complète de {id} en Play (scène {VrShellScene}). Rouvrir la scène de l'XP après.";
        }

        public static string BuildWebGL(string id, string outputFolder)
        {
            if (!File.Exists(DesktopShellScene)) return $"ERREUR scène {DesktopShellScene} absente.";
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (!def.Validate(out var error)) return $"ERREUR fiche {id} invalide : {error}";
            def.UpgradeModules();
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            var scenePath = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) return $"ERREUR scène de {id} introuvable.";
            if (BuildChecks.BlockingModuleProblems(id) is { } blocked) return $"ERREUR {id} : contrôle bloquant\n  - {blocked}";
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                return "ERREUR module WebGL non installé pour cette version d'Unity (Unity Hub > Add modules).";
            if (XpDataPublisher.SupportProblem(def, Core.Modules.XpPlatform.Web) is { } support)
                return $"ERREUR {id} : {support}";
            var host = def.StudioRead().Delivery == Core.Modules.XpDelivery.Host;
            if (host && DataUrlProblem(def.StudioRead().DataUrl) is { } dataProblem)
                return $"ERREUR {id} : {dataProblem}";
            var version = def.StudioRead().AppVersion;
            outputFolder ??= DefaultWebGLPath(id, version);

            var previousTarget = EditorUserBuildSettings.activeBuildTarget;
            var previousGroup = BuildPipeline.GetBuildTargetGroup(previousTarget);
            var productName = PlayerSettings.productName;
            var bundleVersion = PlayerSettings.bundleVersion;
            var scenes = EditorBuildSettings.scenes;
            var fallback = PlayerSettings.WebGL.decompressionFallback;
            var template = PlayerSettings.WebGL.template;
            var savedPipelines = SnapshotPipelines();
            var pipelineChanged = false;
            var clock = Stopwatch.StartNew();
            try
            {
                // Addressables construit pour la cible ACTIVE (voir BuildDesktop) : bascule d'abord.
                if (previousTarget != BuildTarget.WebGL &&
                    !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                    return "ERREUR bascule vers WebGL impossible.";
                XpDataPublisher.SelectActiveGroup();
                PlayerSettings.productName = string.IsNullOrWhiteSpace(def.StudioRead().ProductName) ? def.Id : def.StudioRead().ProductName;
                PlayerSettings.bundleVersion = version;
                // Servable by any static host (no Content-Encoding header needed).
                PlayerSettings.WebGL.decompressionFallback = true;
                // Canvas fills the whole page (Assets/WebGLTemplates/GodMode) instead of the small fixed-size default.
                PlayerSettings.WebGL.template = "PROJECT:GodMode";
                EditorBuildSettings.scenes = XpCatalog.OnlyEnabled(scenes, scenePath);
                if (def.RenderPipelineOf() != null)
                {
                    pipelineChanged = true;
                    UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = def.RenderPipelineOf();
                    WriteQualityPipelines(Enumerable.Repeat(def.RenderPipelineOf(), savedPipelines.Length - 1).ToArray());
                }
                Directory.CreateDirectory(Path.GetFullPath(outputFolder));
                BuildReport report;
                // Fiche « APK unique » : Hub web (empreintes et code des XP en données, contenus des XP écartés).
                using (host ? XpDataPublisher.PrepareHostBuild(def.StudioRead().DataUrl, out _) : null)
                using (new XpBuildContentFilter(id, host ? XpDataPublisher.DataXps().Select(d => d.Id).ToList() : null))
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    // The Kit's desktop shell first (camera, flat UI), it loads the XP's own scene (index 1) on top.
                    scenes = new[] { DesktopShellScene, scenePath },
                    locationPathName = outputFolder,
                    target = BuildTarget.WebGL,
                    targetGroup = BuildTargetGroup.WebGL,
                    options = BuildOptions.None,
                });
                if (report.summary.result != BuildResult.Succeeded)
                    return $"ERREUR build WebGL {report.summary.result} ({report.summary.totalErrors} erreur(s)).";
                EditorPrefs.SetString($"GodMode.XpBuild.LastWebGL.{id}", Path.GetFullPath(outputFolder));
                return $"OK {outputFolder} — {(host ? "Hub web" : "WebGL")} v{version}, {(long)report.summary.totalSize / (1024 * 1024)} Mo, " +
                       $"{clock.Elapsed.TotalMinutes:0.0} min. À servir par un serveur web (pas en file://).";
            }
            catch (Exception e)
            {
                return $"ERREUR build WebGL de {id} : {e.Message}";
            }
            finally
            {
                PlayerSettings.productName = productName;
                PlayerSettings.bundleVersion = bundleVersion;
                PlayerSettings.WebGL.decompressionFallback = fallback;
                PlayerSettings.WebGL.template = template;
                EditorBuildSettings.scenes = scenes;
                if (pipelineChanged) RestorePipelines(savedPipelines);
                if (EditorUserBuildSettings.activeBuildTarget != previousTarget)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previousTarget);
                XpDataPublisher.SelectActiveGroup();
            }
        }

        /// <summary>Dossier par défaut du build PC : <c>Builds/&lt;Id&gt;/Windows-&lt;version&gt;</c>.</summary>
        public static string DefaultDesktopPath(string id, string version) =>
            Path.Combine(BuildsFolder, id, $"Windows-{version}").Replace('\\', '/');

        /// <summary>Dernier build PC de cette XP (chemin de l'exe ; vide si aucun).</summary>
        public static string LastDesktop(string id)
        {
            var path = EditorPrefs.GetString($"GodMode.XpBuild.LastDesktop.{id}", "");
            return File.Exists(path) ? path : "";
        }

        /// <summary>
        /// Build PC (Windows 64 bits, souris / clavier) de l'XP, multi-support étape 4 (2026-12-09) : shell bureau du Kit
        /// (<see cref="DesktopShellScene"/>) puis la scène de l'XP, XR coupé au démarrage. Une fiche « APK unique » (Host)
        /// donne le **Hub PC** : même préparation que l'APK (empreintes, code des XP en données), il charge les données
        /// publiées pour <c>StandaloneWindows64</c> (<c>XpDataPublisher.PublishEverywhere</c>). La fiche doit viser le PC.
        /// Ne consomme pas de version. Bascule la cible le temps du build : en CLI, <c>--detach</c>.
        /// </summary>
        public static string BuildDesktop(string id) => BuildDesktop(id, null);

        public static string BuildDesktop(string id, string outputFolder)
        {
            if (!File.Exists(DesktopShellScene)) return $"ERREUR scène {DesktopShellScene} absente.";
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (!def.Validate(out var error)) return $"ERREUR fiche {id} invalide : {error}";
            def.UpgradeModules();
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            if (XpDataPublisher.SupportProblem(def, Core.Modules.XpPlatform.Desktop) is { } support)
                return $"ERREUR {id} : {support}";
            var scenePath = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) return $"ERREUR scène de {id} introuvable.";
            if (BuildChecks.BlockingModuleProblems(id) is { } blocked) return $"ERREUR {id} : contrôle bloquant\n  - {blocked}";
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                return "ERREUR module Windows Build Support non installé pour cette version d'Unity (Unity Hub > Add modules).";
            var host = def.StudioRead().Delivery == Core.Modules.XpDelivery.Host;
            if (host && DataUrlProblem(def.StudioRead().DataUrl) is { } dataProblem)
                return $"ERREUR {id} : {dataProblem}";
            var version = def.StudioRead().AppVersion;
            outputFolder ??= DefaultDesktopPath(id, version);
            var product = string.IsNullOrWhiteSpace(def.StudioRead().ProductName) ? def.Id : def.StudioRead().ProductName;
            var exe = Path.Combine(outputFolder, product + ".exe").Replace('\\', '/');

            var previousTarget = EditorUserBuildSettings.activeBuildTarget;
            var previousGroup = BuildPipeline.GetBuildTargetGroup(previousTarget);
            var productName = PlayerSettings.productName;
            var bundleVersion = PlayerSettings.bundleVersion;
            var scenes = EditorBuildSettings.scenes;
            var savedPipelines = SnapshotPipelines();
            var pipelineChanged = false;
            // Pas de casque sur PC : XR ne démarre pas (sinon OpenXR cherche un runtime au lancement).
            var xr = UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            var xrInit = xr != null && xr.InitManagerOnStart;
            var removedLoaders = new System.Collections.Generic.List<string>();
            var clock = Stopwatch.StartNew();
            try
            {
                // Addressables construit pour la cible ACTIVE : sans bascule, « Unable to build with the current
                // configuration » puis SBP ErrorException (2026-12-09). Retour à la cible de départ dans le finally.
                if (previousTarget != BuildTarget.StandaloneWindows64 &&
                    !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                    return "ERREUR bascule vers StandaloneWindows64 impossible.";
                XpDataPublisher.SelectActiveGroup();
                if (xr != null) xr.InitManagerOnStart = false;
                // OpenXR se pré-initialise dans le player dès qu'un chargeur est assigné, même sans démarrage auto :
                // « xrGetSystem: XR_ERROR_FORM_FACTOR_UNAVAILABLE » sans casque (Hub PC, 2026-12-09). Chargeurs ôtés
                // le temps du build, remis dans le finally.
                if (xr?.Manager != null)
                    foreach (var loader in xr.Manager.activeLoaders.ToList())
                        if (UnityEditor.XR.Management.Metadata.XRPackageMetadataStore.RemoveLoader(xr.Manager, loader.GetType().FullName, BuildTargetGroup.Standalone))
                            removedLoaders.Add(loader.GetType().FullName);
                PlayerSettings.productName = product;
                PlayerSettings.bundleVersion = version;
                EditorBuildSettings.scenes = XpCatalog.OnlyEnabled(scenes, scenePath);
                if (def.RenderPipelineOf() != null)
                {
                    pipelineChanged = true;
                    UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = def.RenderPipelineOf();
                    WriteQualityPipelines(Enumerable.Repeat(def.RenderPipelineOf(), savedPipelines.Length - 1).ToArray());
                }
                Directory.CreateDirectory(Path.GetFullPath(outputFolder));
                BuildReport report;
                using (host ? XpDataPublisher.PrepareHostBuild(def.StudioRead().DataUrl, out _) : null)
                using (new XpBuildContentFilter(id, host ? XpDataPublisher.DataXps().Select(d => d.Id).ToList() : null))
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        // Shell bureau d'abord (caméra, UI à plat) ; il charge la scène de l'XP (index 1) et survit au
                        // chargement des XP par le Hub.
                        scenes = new[] { DesktopShellScene, scenePath },
                        locationPathName = exe,
                        target = BuildTarget.StandaloneWindows64,
                        targetGroup = BuildTargetGroup.Standalone,
                        options = BuildOptions.None,
                    });
                if (report.summary.result != BuildResult.Succeeded)
                    return $"ERREUR build PC {report.summary.result} ({report.summary.totalErrors} erreur(s)).";
                EditorPrefs.SetString($"GodMode.XpBuild.LastDesktop.{id}", Path.GetFullPath(exe));
                return $"OK {exe} — {(host ? "Hub PC" : "PC")} v{version}, {(long)report.summary.totalSize / (1024 * 1024)} Mo, " +
                       $"{clock.Elapsed.TotalMinutes:0.0} min.";
            }
            catch (Exception e)
            {
                return $"ERREUR build PC de {id} : {e.Message}";
            }
            finally
            {
                if (xr != null) xr.InitManagerOnStart = xrInit;
                foreach (var loader in removedLoaders)
                    UnityEditor.XR.Management.Metadata.XRPackageMetadataStore.AssignLoader(xr.Manager, loader, BuildTargetGroup.Standalone);
                PlayerSettings.productName = productName;
                PlayerSettings.bundleVersion = bundleVersion;
                EditorBuildSettings.scenes = scenes;
                if (pipelineChanged) RestorePipelines(savedPipelines);
                if (EditorUserBuildSettings.activeBuildTarget != previousTarget)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previousTarget);
                XpDataPublisher.SelectActiveGroup();
            }
        }

        /// <summary>
        /// Pose le pipeline de rendu de la fiche sur tout le projet, le remet en sortant. Sans pipeline propre : ne fait rien.
        /// Les variantes de shader d'un build ou d'une publication sont triées d'après lui : une XP publiée sous celui du
        /// projet perdait ses calques de lumière et son Forward+ au casque (grande Vénus noire, 2026-12-23).
        /// </summary>
        internal static IDisposable UsePipelineOf(Evaveo.MRKit.Core.ExperienceDefinition def) => new PipelineScope(def.RenderPipelineOf());

        sealed class PipelineScope : IDisposable
        {
            readonly string[] m_Saved;

            public PipelineScope(UnityEngine.Rendering.RenderPipelineAsset pipeline)
            {
                if (pipeline == null) return;
                m_Saved = SnapshotPipelines();
                UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = pipeline;
                WriteQualityPipelines(Enumerable.Repeat(pipeline, m_Saved.Length - 1).ToArray());
            }

            public void Dispose()
            {
                if (m_Saved != null) RestorePipelines(m_Saved);
            }
        }

        // Pipelines du projet sauvés par CHEMIN d'asset ([0] = Graphics, puis un par niveau de qualité), pas par
        // référence : le build recharge les assets, les objets lus avant deviennent « null » et la restauration
        // écrivait alors None partout (2026-11-25 : tous les matériaux roses, cs:605 puis cs:607).
        static string[] SnapshotPipelines()
        {
            var levels = QualitySettingsLevels(out _);
            var count = levels?.arraySize ?? 0;
            var result = new string[count + 1];
            result[0] = AssetDatabase.GetAssetPath(UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline);
            for (int i = 0; i < count; i++)
                result[i + 1] = AssetDatabase.GetAssetPath(
                    levels.GetArrayElementAtIndex(i).FindPropertyRelative("customRenderPipeline").objectReferenceValue);
            return result;
        }

        static void RestorePipelines(string[] paths)
        {
            var assets = paths.Select(p =>
            {
                if (string.IsNullOrEmpty(p)) return null;
                var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>(p);
                if (asset == null) UnityEngine.Debug.LogError($"[XpBuild] pipeline {p} introuvable à la restauration : à remettre à la main (Graphics / Quality).");
                return asset;
            }).ToArray();
            UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = assets[0];
            WriteQualityPipelines(assets.Skip(1).ToArray());
            AssetDatabase.SaveAssets();
        }

        static void WriteQualityPipelines(UnityEngine.Rendering.RenderPipelineAsset[] values)
        {
            var levels = QualitySettingsLevels(out var so);
            if (levels == null) return;
            for (int i = 0; i < levels.arraySize && i < values.Length; i++)
                levels.GetArrayElementAtIndex(i).FindPropertyRelative("customRenderPipeline").objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static SerializedProperty QualitySettingsLevels(out SerializedObject so)
        {
            so = null;
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (assets == null || assets.Length == 0) return null;
            so = new SerializedObject(assets[0]);
            return so.FindProperty("m_QualitySettings");
        }

        /// <summary>
        /// Installe le dernier APK de l'XP (ou <paramref name="apk"/>) sur tous les casques autorisés, en parallèle,
        /// et l'y lance, sans rebuild. « OK » seulement si chaque casque a réussi ; une ligne par casque.
        /// </summary>
        public static string Install(string id, string apk = null)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            var package = PackageOf(def);
            if (!string.IsNullOrEmpty(apk))
            {
                if (!File.Exists(apk)) return $"ERREUR APK introuvable : {apk}";
                var given = Path.GetFullPath(apk);
                return OnAllDevices($"{Path.GetFileName(apk)} installé et lancé", device => InstallOn(given, package, device));
            }

            // Sans APK donné : chaque casque reçoit le dernier APK buildé pour sa marque (un APK par casque).
            var quest = LastApk(id, Core.Modules.XrHeadset.Quest);
            var pico = LastApk(id, Core.Modules.XrHeadset.Pico);
            if (string.IsNullOrEmpty(quest) && string.IsNullOrEmpty(pico)) return $"ERREUR aucun APK de {id} : builder d'abord.";
            return OnAllDevices("installé et lancé", device =>
            {
                var headset = DeviceHeadset(device);
                var file = headset == Core.Modules.XrHeadset.Pico ? pico : quest;
                return string.IsNullOrEmpty(file)
                    ? $"ERREUR casque {headset} : aucun APK {headset} de {id} (fiche en {HeadsetOf(def)}, XpBuild.SetHeadset puis builder)."
                    : InstallOn(Path.GetFullPath(file), package, device);
            });
        }

        /// <summary>Marque visée par un APK, d'après son nom (<see cref="DefaultApkPath"/> : « -Pico- » = PICO).</summary>
        internal static Core.Modules.XrHeadset ApkHeadset(string apk) =>
            Path.GetFileName(apk).IndexOf("-Pico", StringComparison.OrdinalIgnoreCase) >= 0
                ? Core.Modules.XrHeadset.Pico
                : Core.Modules.XrHeadset.Quest;

        /// <summary>
        /// Un APK n'embarque qu'un chargeur OpenXR : un APK Quest sur un PICO (ou l'inverse) démarre mais tourne mal
        /// (pas d'immersif propre, pas de mains). Le casque d'une autre marque est donc ignoré, jamais installé.
        /// </summary>
        static string InstallOn(string fullApk, string package, string device) =>
            ApkHeadset(fullApk) is var apkHeadset && apkHeadset != DeviceHeadset(device)
                ? $"OK ignoré : APK {apkHeadset}, casque d'une autre marque."
                : InstallOnUnchecked(fullApk, package, device);

        static string InstallOnUnchecked(string fullApk, string package, string device) =>
            Adb($"-s {device} install -r \"{fullApk}\"", out var output, 300000) && output.Contains("Success")
                ? $"{Path.GetFileName(fullApk)} : {LaunchOn(package, device)}"
                : $"ERREUR installation de {Path.GetFileName(fullApk)} : {Last(output)}";

        /// <summary>Marque du casque (adb : fabricant) : PICO si « pico », sinon Quest.</summary>
        static Core.Modules.XrHeadset DeviceHeadset(string device) =>
            Adb($"-s {device} shell getprop ro.product.manufacturer", out var output) &&
            output.IndexOf("pico", StringComparison.OrdinalIgnoreCase) >= 0
                ? Core.Modules.XrHeadset.Pico
                : Core.Modules.XrHeadset.Quest;

        /// <summary>
        /// Installe un APK quelconque (ex. téléchargé du serveur de build) sur les casques autorisés et cochés, puis lance
        /// <paramref name="package"/> : l'identifiant de CET APK (celui de la VR diffère de celui de la MR). Sans package,
        /// installe seulement.
        /// </summary>
        public static string InstallApk(string apk, string package)
        {
            if (string.IsNullOrEmpty(apk) || !File.Exists(apk)) return $"ERREUR APK introuvable : {apk}";
            var full = Path.GetFullPath(apk);
            return OnAllDevices($"{Path.GetFileName(apk)} installé{(string.IsNullOrEmpty(package) ? "" : " et lancé")}", device =>
                ApkHeadset(full) != DeviceHeadset(device)
                    ? $"OK ignoré : APK {ApkHeadset(full)}, casque d'une autre marque."
                    : Adb($"-s {device} install -r \"{full}\"", out var output, 300000) && output.Contains("Success")
                    ? (string.IsNullOrEmpty(package) ? "OK installé." : LaunchOn(package, device))
                    : $"ERREUR installation : {Last(output)}");
        }

        /// <summary>(Re)lance l'XP déjà installée sur tous les casques autorisés.</summary>
        public static string Launch(string id)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            var package = PackageOf(def);
            return OnAllDevices("lancé", d => LaunchOn(package, d));
        }

        static string LaunchOn(string package, string device)
        {
            Adb($"-s {device} shell am force-stop {package}", out _);
            return Adb($"-s {device} shell monkey -p {package} -c android.intent.category.LAUNCHER 1", out var output)
                   && !output.Contains("No activities found")
                ? $"OK {package} lancé."
                : $"ERREUR lancement de {package} : {Last(output)}";
        }

        /// <summary>Version installée sur chaque casque autorisé (versionName / versionCode), pour comparer à la fiche.</summary>
        public static string InstalledVersion(string id)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            var package = PackageOf(def);
            return OnAllDevices("versions lues", d => InstalledVersionOn(package, d));
        }

        /// <summary>Plus haute version de <paramref name="package"/> installée sur les casques autorisés (code 0 : aucun casque / non installé).</summary>
        internal static (string Name, int Code) HighestInstalled(string package)
        {
            try
            {
                var devices = AuthorizedDevices(out _);
                if (devices == null || devices.Length == 0) return (null, 0);
                var results = new string[devices.Length];
                System.Threading.Tasks.Parallel.For(0, devices.Length, i => results[i] = InstalledVersionOn(package, devices[i]));
                (string, int) best = (null, 0);
                foreach (var r in results)
                {
                    var m = System.Text.RegularExpressions.Regex.Match(r ?? "", @"^OK v(.+) \(code (\d+)\)");
                    if (m.Success && int.TryParse(m.Groups[2].Value, out var c) && c > best.Item2)
                        best = (m.Groups[1].Value, c);
                }
                return best;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"[XpBuild] version installée illisible ({e.Message}), build sans vérification.");
                return (null, 0);
            }
        }

        static string InstalledVersionOn(string package, string device)
        {
            if (!Adb($"-s {device} shell dumpsys package {package}", out var output)) return $"ERREUR adb : {Last(output)}";
            string Field(string key) => output.Split('\n').Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith(key + "="))?.Split(' ')[0].Substring(key.Length + 1);
            var name = Field("versionName");
            var code = Field("versionCode");
            return name == null ? $"OK {package} non installé." : $"OK v{name} (code {code}).";
        }

        /// <summary>
        /// Exécute <paramref name="action"/> sur chaque casque autorisé, en parallèle (pas d'API Unity dedans : hors
        /// thread principal). « OK » si tous ont réussi, sinon « ERREUR », puis une ligne « série : résultat » par casque.
        /// </summary>
        static string OnAllDevices(string what, Func<string, string> action)
        {
            var devices = AuthorizedDevices(out var note);
            if (devices == null) return note;
            var results = new string[devices.Length];
            System.Threading.Tasks.Parallel.For(0, devices.Length, i => results[i] = action(devices[i]));
            var failed = results.Count(r => !r.StartsWith("OK"));
            var head = failed == 0 ? $"OK {what} sur {devices.Length} casque(s)" : $"ERREUR sur {failed}/{devices.Length} casque(s)";
            return head + (note != null ? $" ({note})" : "") + "\n"
                   + string.Join("\n", devices.Select((d, i) => $"  {d} : {results[i]}"));
        }

        /// <summary>
        /// Relance l'XP sur le casque, la laisse chauffer 10 s puis lit <paramref name="seconds"/> s de lignes VrApi
        /// (logcat). Le capteur de présence est simulé le temps de la mesure (casque posé sur la table) puis rendu.
        /// La mesure est rangée sur le build de l'historique qui porte la version installée. Bloque l'Editor : en CLI,
        /// lancer avec <c>--detach</c>.
        /// </summary>
        public static string Measure(string id, int seconds = 30)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            var device = FirstDevice(out var deviceError);
            if (device == null) return deviceError;
            Adb($"-s {device} shell am broadcast -a com.oculus.vrpowermanager.prox_close", out _);
            try
            {
                var launch = LaunchOn(PackageOf(def), device);
                if (!launch.StartsWith("OK")) return launch;
                Wait("Démarrage de l'XP…", 10);
                Adb($"-s {device} logcat -c", out _);
                Wait($"Mesure sur le casque ({seconds} s)…", seconds);
                if (!Adb($"-s {device} logcat -d -s VrApi:I", out var log, 60000)) return $"ERREUR logcat : {Last(log)}";
                var perf = PerfSample.Parse(log.Split('\n'));
                if (perf.Lines == 0) return "ERREUR aucune ligne VrApi lue : l'XP tourne-t-elle au premier plan ?";
                // Without anyone wearing the headset, a system dialog (Guardian…) keeps the focus: the numbers are
                // then those of that dialog, not of the XP.
                var package = PackageOf(def);
                if (Adb($"-s {device} shell dumpsys activity activities", out var activities)
                    && activities.Split('\n').FirstOrDefault(l => l.Contains("topResumedActivity")) is { } top && !top.Contains(package))
                    return $"ERREUR l'XP n'avait pas le focus ({top.Trim()}) : porter le casque pendant la mesure.";
                var installed = InstalledVersionOn(PackageOf(def), device);
                var history = BuildHistory.Load(id);
                var record = history.LastOrDefault(r => r.Success && installed.Contains($"v{r.Version} "));
                if (record != null)
                {
                    record.Perf = perf;
                    BuildHistory.Save(id, history);
                }
                return $"OK {perf.FpsAvg:0.0} i/s (min {perf.FpsMin:0}), GPU {perf.GpuPct:0} %, CPU {perf.CpuPct:0} %, "
                       + $"{perf.Stale} images en retard, sur {perf.Lines} s"
                       + (record != null ? $" — rangé sur le build v{record.Version}." : " — version installée absente de l'historique, non rangé.");
            }
            finally
            {
                Adb($"-s {device} shell am broadcast -a com.oculus.vrpowermanager.automation_disable", out _);
                EditorUtility.ClearProgressBar();
            }
        }

        static void Wait(string what, int seconds)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < seconds)
            {
                EditorUtility.DisplayProgressBar("Mesure casque", what, (float)(watch.Elapsed.TotalSeconds / seconds));
                System.Threading.Thread.Sleep(200);
            }
        }

        /// <summary>Casques branchés (adb devices), « OK » puis un par ligne.</summary>
        public static string Devices()
        {
            if (!Adb("devices -l", out var output)) return $"ERREUR adb : {Last(output)}";
            var lines = output.Split('\n').Skip(1).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            return lines.Length == 0 ? "OK aucun casque branché." : "OK " + string.Join("\n", lines);
        }

        static string PackageOf(Core.ExperienceDefinition def) =>
            string.IsNullOrWhiteSpace(def.StudioRead().PackageId) ? PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) : def.StudioRead().PackageId;

        static string FirstDevice(out string error) => AuthorizedDevices(out error)?[0];

        const string k_ExcludedKey = "GodMode.XpBuild.ExcludedDevices";

        /// <summary>Casques décochés (séries). Un casque jamais vu est coché par défaut.</summary>
        static string[] Excluded() =>
            EditorPrefs.GetString(k_ExcludedKey, "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

        public static bool IsDeviceSelected(string serial) => !Excluded().Contains(serial);

        /// <summary>Coche ou décoche un casque pour l'installation / le lancement / la mesure.</summary>
        public static string SetDeviceSelected(string serial, bool selected)
        {
            var excluded = Excluded().Where(s => s != serial);
            if (!selected) excluded = excluded.Append(serial);
            EditorPrefs.SetString(k_ExcludedKey, string.Join(";", excluded));
            return $"OK {serial} {(selected ? "coché" : "décoché")}.";
        }

        /// <summary>Casques autorisés (série, modèle), cochés ou non, pour la liste de la fenêtre.</summary>
        public static (string serial, string model)[] ConnectedDevices()
        {
            if (!Adb("devices -l", out var output)) return Array.Empty<(string, string)>();
            return output.Split('\n').Skip(1).Select(l => l.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                .Where(p => p.Length >= 2 && p[1] == "device")
                .Select(p => (p[0], p.FirstOrDefault(t => t.StartsWith("model:"))?.Substring(6) ?? ""))
                .ToArray();
        }

        /// <summary>
        /// Séries des casques autorisés et cochés (null si aucun, avec l'erreur). Si d'autres attendent
        /// l'autorisation, <paramref name="note"/> le signale sans bloquer les autres.
        /// </summary>
        static string[] AuthorizedDevices(out string note)
        {
            note = null;
            if (!Adb("devices", out var output)) { note = $"ERREUR adb : {Last(output)}"; return null; }
            var listed = output.Split('\n').Skip(1).Select(l => l.Trim().Split('\t')).Where(p => p.Length == 2).ToArray();
            var authorized = listed.Where(p => p[1] == "device").Select(p => p[0]).ToArray();
            var devices = authorized.Where(IsDeviceSelected).ToArray();
            var unauthorized = listed.Count(p => p[1] == "unauthorized");
            if (authorized.Length > 0 && devices.Length == 0)
            {
                note = "ERREUR aucun casque coché.";
                return null;
            }
            if (devices.Length > 0)
            {
                if (unauthorized > 0) note = $"{unauthorized} casque(s) non autorisé(s) ignoré(s)";
                return devices;
            }
            note = unauthorized > 0
                ? "ERREUR casque non autorisé : accepter le débogage USB dans le casque."
                : "ERREUR aucun casque branché.";
            return null;
        }

        static string AdbPath()
        {
            var sdk = AndroidExternalToolsSettings.sdkRootPath;
            var exe = Application.platform == RuntimePlatform.WindowsEditor ? "adb.exe" : "adb";
            var path = string.IsNullOrEmpty(sdk) ? null : Path.Combine(sdk, "platform-tools", exe);
            return path != null && File.Exists(path) ? path : exe;
        }

        static bool Adb(string args, out string output, int timeoutMs = 20000)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(AdbPath(), args)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                });
                var stdout = p.StandardOutput.ReadToEndAsync();
                var stderr = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { p.Kill(); output = "délai dépassé"; return false; }
                output = (stdout.Result + stderr.Result).Replace("\r", "");
                return p.ExitCode == 0;
            }
            catch (Exception e)
            {
                output = e.Message;
                return false;
            }
        }

        static string Last(string output) =>
            output?.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";
    }
}
