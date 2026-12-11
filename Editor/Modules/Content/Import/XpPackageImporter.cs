using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Editor;
using Evaveo.MRKit.Flow;
using Evaveo.MRKit.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evaveo.MRKit.Content.Import
{
    /// <summary>
    /// Importe un paquet XP du storyboard (<c>*.mrkit.zip</c>, format <c>mrkit-xp-package</c>) : crée l'XP du Kit si elle
    /// n'existe pas (<see cref="XpCatalog.Create"/>), range le paquet dans <c>&lt;XP&gt;/Storyboard/</c>, écrit le contenu
    /// Kit converti (<c>Content/content.json</c>, + retouches de <c>content.overrides.json</c>), pose les modules Content
    /// et Localization sur la fiche, branche <see cref="DataXpContent"/> dans la scène, puis appelle les
    /// <see cref="IXpImportHook"/> (textes → table de l'XP). CLI : <see cref="Import"/> renvoie « OK … » / « ERREUR … ».
    /// </summary>
    public static class XpPackageImporter
    {
        const string PoiPointPrefab = "Runtime/Modules/Poi/Prefabs/PF_PoiPoint.prefab";
        const string StepPanelPrefab = "Runtime/Core/UI/Prefabs/PF_MRStepPanel.prefab";

        /// <summary>
        /// CLI : <c>XpPackageImporter.Import("C:/…/solaire.mrkit.zip")</c> (ajouter <c>true</c> pour reprendre une XP
        /// existante jamais importée). Une XP nouvelle déclenche une recompilation : lancer avec <c>--detach</c>.
        /// </summary>
        public static string Import(string zipPath, bool adopt = false)
        {
            try
            {
                if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) return $"ERREUR paquet introuvable : {zipPath}";
                var plan = XpPackagePlan.Make(zipPath, adopt);
                if (!plan.CanApply) return "ERREUR " + plan.Conflict;
                var ctx = Apply(plan);
                return Report(plan, ctx);
            }
            catch (Exception e) { return "ERREUR " + e.Message; }
        }

        /// <summary>Le compte rendu d'un import : « OK … » puis une ligne par note, retouche sauvegardée, problème restant.</summary>
        public static string Report(XpPackagePlan plan, XpImportContext ctx)
        {
            var lines = new List<string>
            {
                $"OK {(ctx.IsNew ? "XP créée" : "XP mise à jour")} : {ctx.XpId} ({plan.Code} {plan.Version}) → {ctx.XpFolder} " +
                $"({ctx.Added.Count} ajouté(s), {ctx.Updated.Count} mis à jour, {ctx.Removed.Count} retiré(s))",
            };
            lines.AddRange(plan.Notes);
            lines.AddRange(plan.Errors.Select(e => "ATTENTION erreur signalée par le storyboard : " + e));
            lines.AddRange(ctx.Log);
            lines.AddRange(plan.ContentProblems.Select(p => "ATTENTION contenu : " + p));
            return string.Join("\n", lines);
        }

        public static XpImportContext Apply(XpPackagePlan plan)
        {
            if (!plan.CanApply) throw new InvalidOperationException(plan.Conflict);
            var ctx = new XpImportContext
            {
                XpId = plan.XpId, XpFolder = plan.XpFolder, PackageFolder = plan.PackageFolder, IsNew = plan.IsNew,
                Uid = plan.Uid, Code = plan.Code, Title = plan.Title, Version = plan.Version, PreviousVersion = plan.PreviousVersion,
                Languages = plan.Languages, DefaultLanguage = plan.DefaultLanguage, Manifest = plan.Manifest,
            };

            // 1. L'XP du Kit : fiche, scène, plateau (gabarits du Studio).
            if (XpCatalog.Find(plan.XpId) == null)
            {
                if (Directory.Exists(plan.XpFolder))
                    throw new InvalidOperationException($"{plan.XpFolder} existe sans fiche d'XP : le déplacer ou créer l'XP « {plan.XpId} » d'abord.");
                var created = XpCatalog.Create(plan.XpId);
                if (!created.StartsWith("OK")) throw new InvalidOperationException(created);
                ctx.Log.Add(created);
            }

            // 2. Fichiers.
            WriteFiles(plan, ctx);
            AssetDatabase.Refresh();

            // 3. Fiche et scène.
            var def = XpCatalog.Find(plan.XpId);
            if (def == null) throw new InvalidOperationException($"fiche de {plan.XpId} introuvable après création.");
            SetupDefinition(def, plan, ctx);
            WireScene(def, ctx);

            // 4. Ce que les modules ajoutent (textes…).
            XpImportHooks.Run(ctx);
            AssetDatabase.SaveAssets();
            var report = Report(plan, ctx);
            Debug.Log("[MRKit] import " + report);
            return ctx;
        }

        // ------------------------------------------------------------------------------------------------ fichiers
        static void WriteFiles(XpPackagePlan plan, XpImportContext ctx)
        {
            var backup = $"{plan.PackageFolder}/{XpPackagePlan.BackupDir}/{DateTime.Now:yyyyMMdd-HHmmss}";
            var record = new XpPackagePlan.ImportRecord
            {
                uid = plan.Uid, code = plan.Code, xpId = plan.XpId, version = plan.Version, packageHash = plan.PackageHash,
                importedAt = DateTime.UtcNow.ToString("o"), generator = plan.Manifest.TryGetValue("generator", out var g) ? g as string : null,
            };
            Directory.CreateDirectory(plan.PackageFolder);
            AssetDatabase.StartAssetEditing();
            try
            {
                using var zip = XpPackagePlan.OpenZip(plan.PackagePath);
                foreach (var f in plan.Files)
                {
                    var isContent = f.Path == XpPackagePlan.ContentFile;
                    var abs = isContent ? $"{plan.XpFolder}/{f.Path}" : $"{plan.PackageFolder}/{f.Path}";
                    if (f.LocalEdit && f.Action != XpFileAction.Same && File.Exists(abs))
                    {
                        var b = $"{backup}/{f.Path}";
                        Directory.CreateDirectory(Path.GetDirectoryName(b)!);
                        File.Copy(abs, b, true);
                        ctx.Log.Add($"ATTENTION retouche locale de {f.Path} remplacée, copie dans {backup}");
                    }
                    switch (f.Action)
                    {
                        case XpFileAction.Remove:
                            File.Delete(abs);
                            if (File.Exists(abs + ".meta")) File.Delete(abs + ".meta");
                            ctx.Removed.Add(f.Path);
                            continue;
                        case XpFileAction.Add:
                        case XpFileAction.Update:
                            Directory.CreateDirectory(Path.GetDirectoryName(abs)!);
                            if (isContent) File.WriteAllBytes(abs, plan.ContentBytes);
                            else
                            {
                                using var src = zip.GetEntry(f.Path)!.Open();
                                using var dst = File.Create(abs);
                                src.CopyTo(dst);
                            }
                            (f.Action == XpFileAction.Add ? ctx.Added : ctx.Updated).Add(f.Path);
                            break;
                    }
                    record.files[f.Path] = f.Sha;
                }
                var overrides = $"{plan.XpFolder}/{XpPackagePlan.OverridesFile}";
                if (!File.Exists(overrides))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(overrides)!);
                    File.WriteAllText(overrides, "{\n}\n");
                    ctx.Log.Add($"Créé : {XpPackagePlan.OverridesFile} (retouches du contenu, jamais écrasé par l'import)");
                }
                File.WriteAllText($"{plan.PackageFolder}/{XpPackagePlan.RecordFile}", record.ToJson());
            }
            finally { AssetDatabase.StopAssetEditing(); }
        }

        // -------------------------------------------------------------------------------------------------- fiche
        static void SetupDefinition(ExperienceDefinition def, XpPackagePlan plan, XpImportContext ctx)
        {
            foreach (var module in new[] { ContentConfig.Id, "Localization" })
            {
                var r = XpModules.Add(def, module);
                if (!r.StartsWith("OK")) ctx.Log.Add($"ATTENTION module {module} : {r}");
                else if (!r.StartsWith("OK déjà")) ctx.Log.Add($"Fiche : {r}");
            }
            var content = AssetDatabase.LoadAssetAtPath<TextAsset>($"{plan.XpFolder}/{XpPackagePlan.ContentFile}");
            var so = new SerializedObject(def);
            var element = ModuleConfigEditing.FindModule(so, ContentConfig.Id);
            if (element != null && content != null)
            {
                var prop = element.FindPropertyRelative("m_Content");
                if (prop.objectReferenceValue != content)
                {
                    prop.objectReferenceValue = content;
                    ctx.Log.Add($"Fiche : Content.m_Content = {XpPackagePlan.ContentFile}");
                }
            }
            // Le titre du storyboard devient le nom affiché tant que personne ne l'a changé dans Unity.
            var display = so.FindProperty("m_DisplayName");
            if (!string.IsNullOrWhiteSpace(plan.Title) && (display.stringValue == def.Id || display.stringValue.Length == 0))
                display.stringValue = plan.Title;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
            AssetDatabase.SaveAssetIfDirty(def);
        }

        // -------------------------------------------------------------------------------------------------- scène
        /// <summary>
        /// Pose <see cref="DataXpContent"/> à côté de l'<see cref="XpBootstrap"/> (lancé par <see cref="XpContent"/>), avec
        /// le point du Kit et une fiche <c>PF_MRStepPanel</c> cachée ; ne touche à rien si la scène en a déjà un.
        /// </summary>
        static void WireScene(ExperienceDefinition def, XpImportContext ctx)
        {
            var scenePath = def.ScenePath;
            if (string.IsNullOrEmpty(scenePath) || !File.Exists(scenePath))
            {
                ctx.Log.Add($"ATTENTION scène de {def.Id} introuvable : DataXpContent non branché.");
                return;
            }
            var already = EditorSceneManager.GetSceneByPath(scenePath);
            var wasOpen = already.IsValid() && already.isLoaded;
            if (wasOpen && already.isDirty)
            {
                ctx.Log.Add($"ATTENTION {scenePath} ouverte avec des changements non enregistrés : DataXpContent non vérifié (enregistrer puis réimporter).");
                return;
            }
            var scene = wasOpen ? already : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                if (roots.Any(r => r.GetComponentInChildren<DataXpContent>(true) != null)) return;
                var bootstrap = roots.SelectMany(r => r.GetComponentsInChildren<XpBootstrap>(true)).FirstOrDefault();
                if (bootstrap == null)
                {
                    ctx.Log.Add($"ATTENTION aucun XpBootstrap dans {scenePath} : DataXpContent non branché.");
                    return;
                }
                var go = bootstrap.gameObject;
                if (go.GetComponent<XpContent>() == null) go.AddComponent<XpContent>();
                var bso = new SerializedObject(bootstrap);
                var entry = bso.FindProperty("m_Content");
                if (entry != null && entry.objectReferenceValue == null)
                {
                    entry.objectReferenceValue = go.GetComponent<XpContent>();
                    bso.ApplyModifiedPropertiesWithoutUndo();
                }

                var data = go.AddComponent<DataXpContent>();
                var dso = new SerializedObject(data);
                dso.FindProperty("m_PointPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>($"{MRKitPaths.Root}/{PoiPointPrefab}");
                var panelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{MRKitPaths.Root}/{StepPanelPrefab}");
                if (panelPrefab != null)
                {
                    var panel = (GameObject)PrefabUtility.InstantiatePrefab(panelPrefab, scene);
                    panel.name = "Fiche (XP en données)";
                    panel.SetActive(false);
                    dso.FindProperty("m_Panel").objectReferenceValue = panel.GetComponentInChildren<MRStepPanel>(true);
                }
                dso.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                ctx.Log.Add($"Scène : DataXpContent branché sur {go.name} ({scenePath}).");
            }
            finally
            {
                if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
