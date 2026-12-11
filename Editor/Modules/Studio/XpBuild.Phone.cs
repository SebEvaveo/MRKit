using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;

namespace Evaveo.MRKit.Editor
{
    public static partial class XpBuild
    {
        /// <summary>Scène Kit de la variante téléphone (<c>Evaveo.MRKit.Phone.PhoneShell</c>), chargée avant celle de l'XP.</summary>
        public const string PhoneShellScene = "Packages/com.evaveo.mrkit/Runtime/Modules/Phone/PhoneShell.unity";

        const string k_ArCoreLoader = "UnityEngine.XR.ARCore.ARCoreLoader";

        /// <summary>APK téléphone : <c>Builds/&lt;Id&gt;/&lt;Id&gt;-Phone-&lt;version&gt;.apk</c>.</summary>
        public static string DefaultPhonePath(string id, string version) =>
            Path.Combine(BuildsFolder, id, $"{id}-Phone-{version}.apk").Replace('\\', '/');

        /// <summary>Dernier APK téléphone de cette XP (vide si aucun).</summary>
        public static string LastPhone(string id)
        {
            var path = EditorPrefs.GetString($"GodMode.XpBuild.LastPhone.{id}", "");
            return File.Exists(path) ? path : "";
        }

        /// <summary>
        /// Build téléphone Android (ARCore, tactile) : shell <see cref="PhoneShellScene"/> puis la scène de l'XP, un APK à
        /// part de celui du casque. Le temps du build, le chargeur XR Android passe d'OpenXR à ARCore et les features
        /// Meta sont décochées (rien de Quest dans le manifeste), puis tout est remis. Sur une fiche « APK unique » :
        /// le <b>Hub téléphone</b>, qui lit les XP publiées pour Android (mêmes données que le casque). La fiche doit viser
        /// le téléphone. Ne consomme pas de version.
        /// </summary>
        public static string BuildPhone(string id) => BuildPhone(id, null);

        public static string BuildPhone(string id, string outputApk)
        {
            if (!File.Exists(PhoneShellScene)) return $"ERREUR scène {PhoneShellScene} absente.";
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            if (!def.Validate(out var error)) return $"ERREUR fiche {id} invalide : {error}";
            def.UpgradeModules();
            if (XpSheet.MissingStudio(def) is { } noStudio) return noStudio;
            if (XpDataPublisher.SupportProblem(def, Core.Modules.XpPlatform.Phone) is { } support)
                return $"ERREUR {id} : {support}";
            var scenePath = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) return $"ERREUR scène de {id} introuvable.";
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                return "ERREUR la cible active n'est pas Android.";
            if (!ArCoreInstalled())
                return "ERREUR paquet com.unity.xr.arcore absent (Packages/manifest.json) : le téléphone a besoin d'ARCore.";
            var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (general?.Manager == null) return "ERREUR réglages XR Android absents (Project Settings > XR Plug-in Management).";

            var host = def.StudioRead().Delivery == Core.Modules.XpDelivery.Host;
            if (host && DataUrlProblem(def.StudioRead().DataUrl) is { } dataProblem)
                return $"ERREUR {id} : {dataProblem}";
            var version = def.StudioRead().AppVersion;
            outputApk ??= DefaultPhonePath(id, version);

            var productName = PlayerSettings.productName;
            var appId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            var bundleVersion = PlayerSettings.bundleVersion;
            var bundleCode = PlayerSettings.Android.bundleVersionCode;
            var icons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            var iconChanged = false;
            var graphics = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            var autoGraphics = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android);
            var orientation = PlayerSettings.defaultInterfaceOrientation;
            var rotations = (PlayerSettings.allowedAutorotateToPortrait, PlayerSettings.allowedAutorotateToPortraitUpsideDown,
                PlayerSettings.allowedAutorotateToLandscapeLeft, PlayerSettings.allowedAutorotateToLandscapeRight);
            var scenes = EditorBuildSettings.scenes;
            var savedPipelines = SnapshotPipelines();
            var pipelineChanged = false;
            var removedLoaders = new List<string>();
            var arCoreAdded = false;
            var openXr = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var featuresOff = new List<UnityEngine.XR.OpenXR.Features.OpenXRFeature>();
            var clock = Stopwatch.StartNew();
            SessionState.SetBool("MRKit.BuildingPhone", true);
            try
            {
                // Un APK = un chargeur : OpenXR ôté (il chercherait un casque au lancement), ARCore à sa place.
                foreach (var loader in general.Manager.activeLoaders.ToList())
                    if (XRPackageMetadataStore.RemoveLoader(general.Manager, loader.GetType().FullName, BuildTargetGroup.Android))
                        removedLoaders.Add(loader.GetType().FullName);
                if (!XRPackageMetadataStore.AssignLoader(general.Manager, k_ArCoreLoader, BuildTargetGroup.Android))
                    return "ERREUR chargeur ARCore impossible à activer pour Android (paquet ARCore à jour ?).";
                arCoreAdded = true;
                // Post-processeurs Meta (Boundaryless…) : ils ne touchent pas au manifeste sans « Meta Quest Support ».
                if (openXr != null)
                    foreach (var f in openXr.GetFeatures())
                        if (f.enabled && f.GetType().Name == "MetaQuestFeature")
                        {
                            f.enabled = false;
                            featuresOff.Add(f);
                        }

                // Vulkan gardé (celui du casque) : l'image caméra ARCore passe par ARCommandBufferSupportRendererFeature,
                // posée sur les renderers AR. Testé le 2026-12-10 : OpenGL ES 3 + cette feature fait planter ARCore au
                // démarrage (SIGSEGV dans libarcore_c). Téléphone en paysage uniquement (décision du 2026-12-10) : les
                // deux sens du paysage, jamais de portrait ; les placements « téléphone » des panneaux sont faits pour ça.
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
                PlayerSettings.allowedAutorotateToPortrait = false;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
                PlayerSettings.allowedAutorotateToLandscapeLeft = true;
                PlayerSettings.allowedAutorotateToLandscapeRight = true;
                PlayerSettings.productName = string.IsNullOrWhiteSpace(def.StudioRead().ProductName) ? def.Id : def.StudioRead().ProductName;
                if (!string.IsNullOrWhiteSpace(def.StudioRead().PackageId))
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, def.StudioRead().PackageId);
                PlayerSettings.bundleVersion = version;
                PlayerSettings.Android.bundleVersionCode = Math.Max(1, def.StudioRead().VersionCode);
                if (def.StudioRead().Icon != null)
                {
                    PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { def.StudioRead().Icon }, IconKind.Any);
                    iconChanged = true;
                }
                var buildScenes = new[] { PhoneShellScene, scenePath };
                EditorBuildSettings.scenes = buildScenes.Select(s => new EditorBuildSettingsScene(s, true)).ToArray();
                if (def.RenderPipelineOf() != null)
                {
                    pipelineChanged = true;
                    UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = def.RenderPipelineOf();
                    WriteQualityPipelines(Enumerable.Repeat(def.RenderPipelineOf(), savedPipelines.Length - 1).ToArray());
                }
                if (string.IsNullOrWhiteSpace(outputApk) || !outputApk.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                    return $"ERREUR chemin de sortie \"{outputApk}\" invalide (fichier .apk attendu).";
                var dir = Path.GetDirectoryName(Path.GetFullPath(outputApk));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                BuildReport report;
                using (host ? XpDataPublisher.PrepareHostBuild(def.StudioRead().DataUrl, out _) : null)
                using (new XpBuildContentFilter(id, host ? XpDataPublisher.DataXps().Select(d => d.Id).ToList() : null))
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = buildScenes,
                        locationPathName = outputApk,
                        target = BuildTarget.Android,
                        targetGroup = BuildTargetGroup.Android,
                        options = BuildOptions.None,
                    });
                if (report.summary.result != BuildResult.Succeeded)
                    return $"ERREUR build téléphone {report.summary.result} ({report.summary.totalErrors} erreur(s)).";
                EditorPrefs.SetString($"GodMode.XpBuild.LastPhone.{id}", Path.GetFullPath(outputApk));
                var bytes = File.Exists(outputApk) ? new FileInfo(outputApk).Length : (long)report.summary.totalSize;
                return $"OK {outputApk} — {(host ? "Hub téléphone" : "téléphone")} v{version}, {bytes / (1024 * 1024)} Mo, " +
                       $"{clock.Elapsed.TotalMinutes:0.0} min.";
            }
            catch (Exception e)
            {
                return $"ERREUR build téléphone de {id} : {e.Message}";
            }
            finally
            {
                SessionState.EraseBool("MRKit.BuildingPhone");
                if (arCoreAdded)
                    XRPackageMetadataStore.RemoveLoader(general.Manager, k_ArCoreLoader, BuildTargetGroup.Android);
                foreach (var loader in removedLoaders)
                    XRPackageMetadataStore.AssignLoader(general.Manager, loader, BuildTargetGroup.Android);
                foreach (var f in featuresOff)
                    f.enabled = true;
                if (featuresOff.Count > 0)
                {
                    EditorUtility.SetDirty(openXr);
                    AssetDatabase.SaveAssetIfDirty(openXr);
                }
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, autoGraphics);
                if (!autoGraphics) PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, graphics);
                PlayerSettings.defaultInterfaceOrientation = orientation;
                (PlayerSettings.allowedAutorotateToPortrait, PlayerSettings.allowedAutorotateToPortraitUpsideDown,
                    PlayerSettings.allowedAutorotateToLandscapeLeft, PlayerSettings.allowedAutorotateToLandscapeRight) = rotations;
                PlayerSettings.productName = productName;
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, appId);
                PlayerSettings.bundleVersion = bundleVersion;
                PlayerSettings.Android.bundleVersionCode = bundleCode;
                if (iconChanged) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, icons, IconKind.Any);
                EditorBuildSettings.scenes = scenes;
                if (pipelineChanged) RestorePipelines(savedPipelines);
            }
        }

        /// <summary>Variante téléphone en Play dans l'Editor (shell téléphone + scène de l'XP ; pas de caméra AR sur PC).</summary>
        public static string PlayPhone(string id)
        {
            var def = XpCatalog.FindDefinition(id);
            if (def == null) return $"ERREUR aucune XP \"{id}\".";
            var scenePath = XpCatalog.ScenePathOf(def);
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath)) return $"ERREUR scène de {id} introuvable.";
            if (!File.Exists(PhoneShellScene)) return $"ERREUR scène {PhoneShellScene} absente.";
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return "ERREUR scènes modifiées non sauvées.";
            EditorPrefs.SetString("GodMode.Phone.Scene", scenePath);   // PhoneShell.EditorSceneKey (module hors de portée du Studio)
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(PhoneShellScene);
            EditorApplication.EnterPlaymode();
            return $"OK variante téléphone de {id} en Play (scène {PhoneShellScene}). Rouvrir la scène de l'XP après.";
        }

        /// <summary>
        /// Adresse des données d'un Hub : une adresse du réseau local qui n'est plus celle de ce PC (IP changée) et ne
        /// répond pas donne un Hub qui ne trouve jamais sa bibliothèque. Null si elle est bonne (ce PC, ou elle répond).
        /// </summary>
        public static string DataUrlProblem(string dataUrl)
        {
            if (string.IsNullOrWhiteSpace(dataUrl)) return "adresse des données vide (fiche, module Studio).";
            if (!Uri.TryCreate(dataUrl, UriKind.Absolute, out var uri)) return $"adresse des données « {dataUrl} » invalide.";
            if (!System.Net.IPAddress.TryParse(uri.Host, out var ip)) return null;   // nom d'hôte : on lui fait confiance
            var local = LocalAddresses();
            if (local.Contains(uri.Host)) return null;
            if (Reachable(uri)) return null;
            return $"adresse des données {uri.Host}:{uri.Port} injoignable et ce n'est pas ce PC (adresses : {string.Join(", ", local)}). " +
                   $"Corriger la fiche : XpBuild.SetDelivery(id, \"Host\", \"http://{local.FirstOrDefault() ?? "?"}:{uri.Port}\").";
        }

        static List<string> LocalAddresses() =>
            System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
                            n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                .Select(a => a.Address.ToString()).Distinct().ToList();

        static bool Reachable(Uri uri)
        {
            try
            {
                using var client = new System.Net.Sockets.TcpClient();
                return client.ConnectAsync(uri.Host, uri.Port).Wait(1500) && client.Connected;
            }
            catch
            {
                return false;
            }
        }

        static bool ArCoreInstalled() =>
            AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Unity.XR.ARCore");
    }
}
