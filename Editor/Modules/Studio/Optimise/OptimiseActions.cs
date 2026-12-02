using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// The « Appliquer » of the Optimisation tab. Every action is journalled (<see cref="OptimisationJournal"/>) with
    /// the value it replaced, and <see cref="Revert"/> puts it back — refused if it was changed by hand since. Actions on
    /// a setting shared by every XP (pipeline, OpenXR, rig) say so in the tab. Nothing runs during a build.
    /// </summary>
    public static class OptimiseActions
    {
        public const string MergeAction = MeshMerger.Action;
        public const string CapTexturesAction = "CapTextures";
        public const string ShadowsAction = "Shadows";
        public const string LodFadeAction = "LodFade";
        public const string FoveationAction = "Foveation";
        public const string SymmetricAction = "Symmetric";
        public const string CleanFbxAction = "CleanFbx";
        public const string HideAction = "Hide";

        const string k_OpenXrSettings = "Assets/XR/Settings/OpenXR Package Settings.asset";
        const string k_Rig = "Packages/com.evaveo.mrkit/Runtime/Core/Rig/MRInteractionSetup.prefab";
        const string k_FoveationType = "UnityEngine.XR.Templates.MRTTabletopAssets.XrFoveation, Evaveo.MRKit.Rig";

        /// <summary>Runs the action a report line names. <paramref name="option"/> = texture size for CapTextures.</summary>
        public static string Apply(string xpId, string action, string arg, string arg2, int option = 0)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            return action switch
            {
                MergeAction => MeshMerger.Merge(xpId, arg, arg2, MergedFolderOf(arg)),
                CapTexturesAction => CapTexturesAndroid(xpId, arg, option > 0 ? option : 512),
                ShadowsAction => SetShadowsForTable(xpId),
                LodFadeAction => SetLodCrossFade(xpId, false),
                FoveationAction => EnableFoveation(xpId),
                SymmetricAction => SetSymmetricProjection(xpId, true),
                CleanFbxAction => CleanFbxImports(xpId),
                _ => "ERREUR action inconnue : " + action,
            };
        }

        public static string MergedFolderOf(string prefabPath) =>
            Path.Combine(Path.GetDirectoryName(prefabPath)!, Path.GetFileNameWithoutExtension(prefabPath) + "_Merged").Replace('\\', '/');

        // ----------------------------------------------------------------------------------------------- textures

        /// <summary>Android-only size cap of every texture under <paramref name="folder"/> (never raises one).</summary>
        public static string CapTexturesAndroid(string xpId, string folder, int maxSize)
        {
            var before = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
                    continue;
                var android = ti.GetPlatformTextureSettings("Android");
                var current = android.overridden ? android.maxTextureSize : ti.maxTextureSize;
                if (current <= maxSize)
                    continue;
                before.Add($"{guid}={(android.overridden ? 1 : 0)},{android.maxTextureSize}");
                android.overridden = true;
                android.maxTextureSize = maxSize;
                ti.SetPlatformTextureSettings(android);
                ti.SaveAndReimport();
            }
            if (before.Count == 0)
                return $"OK rien à plafonner sous {folder} (déjà ≤ {maxSize})";
            var log = OptimisationJournal.Load();
            var e = log.Add(xpId, CapTexturesAction, folder, "android.maxSize", string.Join(";", before), TextureState(before));
            OptimisationJournal.Save(log);
            return $"OK {before.Count} textures plafonnées à {maxSize} sur Android sous {folder} (entrée {e.Id})";
        }

        // Current Android override of the textures an entry changed, in the form the entry stored after applying.
        static string TextureState(IEnumerable<string> entries) =>
            string.Join(";", entries.Select(e => e.Split('=')[0]).Select(guid =>
            {
                var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
                var a = ti?.GetPlatformTextureSettings("Android");
                return a == null ? $"{guid}=?" : $"{guid}={(a.overridden ? 1 : 0)},{a.maxTextureSize}";
            }));

        // -------------------------------------------------------------------------------------------- pipeline

        static readonly string[] k_ShadowFields = { "m_ShadowDistance", "m_ShadowCascadeCount", "m_MainLightShadowmapResolution", "m_AdditionalLightShadowsSupported" };

        /// <summary>Kit — every XP: 1 cascade, 3 m, 1024, no additional light shadows (a board on a table).</summary>
        public static string SetShadowsForTable(string xpId) =>
            SetFields(xpId, ShadowsAction, BoardAnalyzer.AndroidPipeline(out _), k_ShadowFields, new[] { "3", "1", "1024", "0" });

        /// <summary>Kit — every XP: LOD cross-fade on or off.</summary>
        public static string SetLodCrossFade(string xpId, bool on) =>
            SetFields(xpId, LodFadeAction, BoardAnalyzer.AndroidPipeline(out _), new[] { "m_EnableLODCrossFade" }, new[] { on ? "1" : "0" });

        // ------------------------------------------------------------------------------------------------- XR

        public static List<Object> OpenXrObjects() => AssetDatabase.LoadAllAssetsAtPath(k_OpenXrSettings).Where(o => o != null).ToList();

        public static Object Find(List<Object> objects, string name) => objects.FirstOrDefault(o => o.name == name);

        /// <summary>Kit — every XP: Foveated Rendering feature + SRP Foveation API on Android, and the rig's level component.</summary>
        public static string EnableFoveation(string xpId)
        {
            var xr = OpenXrObjects();
            var feature = Find(xr, "FoveatedRenderingFeature Android");
            var android = Find(xr, "Android");
            if (feature == null || android == null)
                return "ERREUR réglages OpenXR Android introuvables";
            var a = SetFields(xpId, FoveationAction, feature, new[] { "m_enabled" }, new[] { "1" });
            if (!a.StartsWith("OK"))
                return a;
            var b = SetFields(xpId, FoveationAction, android, new[] { "m_foveatedRenderingApi" }, new[] { "1" });
            var c = AddRigFoveation(xpId);
            return $"{b} ; {c}";
        }

        static string AddRigFoveation(string xpId)
        {
            var type = Type.GetType(k_FoveationType);
            if (type == null)
                return "ERREUR composant XrFoveation introuvable";
            var root = PrefabUtility.LoadPrefabContents(k_Rig);
            try
            {
                if (root.GetComponent(type) != null)
                    return "OK rig : XrFoveation déjà là";
                root.AddComponent(type);
                PrefabUtility.SaveAsPrefabAsset(root, k_Rig);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            var log = OptimisationJournal.Load();
            log.Add(xpId, FoveationAction, AssetDatabase.AssetPathToGUID(k_Rig) + ":", "XrFoveation", "0", "1");
            OptimisationJournal.Save(log);
            return "OK rig : XrFoveation ajouté (niveau réglable dans l'Inspector)";
        }

        /// <summary>Kit — every XP: symmetric projection (Quest 3, Vulkan).</summary>
        /// <summary>
        /// Symmetric projection, and on « on » the Quest 1 target unticked with it: OpenXR refuses to build while
        /// both are set (« only available on Quest 2 or higher »). Both go in one journal entry.
        /// </summary>
        public static string SetSymmetricProjection(string xpId, bool on)
        {
            var feature = Find(OpenXrObjects(), "MetaQuestFeature Android");
            var fields = new List<string> { "m_symmetricProjection" };
            var values = new List<string> { on ? "1" : "0" };
            var quest1 = feature == null ? null : Quest1Enabled(feature);
            if (on && quest1 != null)
            {
                fields.Add(quest1);
                values.Add("0");
            }
            return SetFields(xpId, SymmetricAction, feature, fields.ToArray(), values.ToArray());
        }

        /// <summary>Property path of the Quest 1 target's « enabled » on the Meta Quest feature, or null.</summary>
        internal static string Quest1Enabled(Object feature)
        {
            var devices = new SerializedObject(feature).FindProperty("targetDevices");
            for (var i = 0; devices != null && i < devices.arraySize; i++)
                if (devices.GetArrayElementAtIndex(i).FindPropertyRelative("manifestName")?.stringValue == "quest")
                    return $"targetDevices.Array.data[{i}].enabled";
            return null;
        }

        // ------------------------------------------------------------------------------------------------- FBX

        /// <summary>
        /// The board's models stop importing a rig, animations, cameras and lights they do not use. Models with
        /// animation clips are left alone.
        /// </summary>
        public static string CleanFbxImports(string xpId)
        {
            var def = XpCatalog.Find(xpId);
            if (def == null || def.Board == null)
                return "ERREUR aucun plateau";
            var before = new List<string>();
            foreach (var path in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(def.Board), true))
            {
                if (AssetImporter.GetAtPath(path) is not ModelImporter mi || mi.animationType == ModelImporterAnimationType.Human)
                    continue;
                if (mi.clipAnimations.Length > 0 || mi.defaultClipAnimations.Length > 0)
                    continue;
                if (mi.animationType == ModelImporterAnimationType.None && !mi.importAnimation && !mi.importCameras && !mi.importLights)
                    continue;
                before.Add($"{AssetDatabase.AssetPathToGUID(path)}={(int)mi.animationType},{B(mi.importAnimation)},{B(mi.importCameras)},{B(mi.importLights)}");
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.SaveAndReimport();
            }
            if (before.Count == 0)
                return "OK aucun modèle à nettoyer";
            var log = OptimisationJournal.Load();
            var e = log.Add(xpId, CleanFbxAction, "fbx", "import", string.Join(";", before), FbxState(before));
            OptimisationJournal.Save(log);
            return $"OK {before.Count} modèles nettoyés (entrée {e.Id})";
        }

        static string B(bool b) => b ? "1" : "0";

        static string FbxState(IEnumerable<string> entries) =>
            string.Join(";", entries.Select(e => e.Split('=')[0]).Select(guid =>
            {
                var mi = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                return mi == null ? $"{guid}=?" : $"{guid}={(int)mi.animationType},{B(mi.importAnimation)},{B(mi.importCameras)},{B(mi.importLights)}";
            }));

        // ------------------------------------------------------------------------------------------------ hide

        /// <summary>Switches renderers off in a prefab (paths from its root, name path). CLI and agents.</summary>
        public static string HideRenderers(string xpId, string prefabPath, string[] paths)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            var done = new List<string>();
            try
            {
                foreach (var p in paths)
                {
                    var t = root.transform.Find(p);
                    if (t != null && t.TryGetComponent<Renderer>(out var r) && r.enabled)
                    {
                        r.enabled = false;
                        done.Add(p);
                    }
                }
                if (done.Count > 0)
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            if (done.Count == 0)
                return "OK rien à masquer";
            var log = OptimisationJournal.Load();
            var e = log.Add(xpId, HideAction, AssetDatabase.AssetPathToGUID(prefabPath) + ":", "enabled", string.Join("\n", done), "0");
            OptimisationJournal.Save(log);
            return $"OK {done.Count} renderers masqués (entrée {e.Id})";
        }

        // ---------------------------------------------------------------------------------------------- revert

        /// <summary>Undoes one journal entry, if nothing changed it since.</summary>
        public static string Revert(string entryId)
        {
            var busy = XpEditorExtensions.BusyReason();
            if (busy != null)
                return busy;
            var log = OptimisationJournal.Load();
            var e = log.Find(entryId);
            if (e == null)
                return "ERREUR entrée inconnue : " + entryId;
            if (e.Action == MergeAction)
                return MeshMerger.Revert(entryId);
            var handler = XpJournalHandlers.For(e.Action);
            if (handler != null)
                return handler.Revert(entryId);
            if (e.Action.StartsWith("Evabox", StringComparison.Ordinal))
                return "ERREUR action Evabox : le paquet Evabox n'est pas installé (ou ne compile pas) sur cette machine";

            string current;
            Action undo;
            switch (e.Action)
            {
                case CapTexturesAction:
                {
                    var items = e.OldValue.Split(';');
                    current = TextureState(items);
                    undo = () =>
                    {
                        foreach (var item in items)
                        {
                            var kv = item.Split('=');
                            var v = kv[1].Split(',');
                            if (AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(kv[0])) is not TextureImporter ti)
                                continue;
                            var a = ti.GetPlatformTextureSettings("Android");
                            a.overridden = v[0] == "1";
                            a.maxTextureSize = int.Parse(v[1]);
                            ti.SetPlatformTextureSettings(a);
                            ti.SaveAndReimport();
                        }
                    };
                    break;
                }
                case CleanFbxAction:
                {
                    var items = e.OldValue.Split(';');
                    current = FbxState(items);
                    undo = () =>
                    {
                        foreach (var item in items)
                        {
                            var kv = item.Split('=');
                            var v = kv[1].Split(',');
                            if (AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(kv[0])) is not ModelImporter mi)
                                continue;
                            mi.animationType = (ModelImporterAnimationType)int.Parse(v[0]);
                            mi.importAnimation = v[1] == "1";
                            mi.importCameras = v[2] == "1";
                            mi.importLights = v[3] == "1";
                            mi.SaveAndReimport();
                        }
                    };
                    break;
                }
                case HideAction:
                {
                    var prefab = AssetDatabase.GUIDToAssetPath(e.Target.TrimEnd(':'));
                    var paths = e.OldValue.Split('\n');
                    current = "0";
                    undo = () =>
                    {
                        var root = PrefabUtility.LoadPrefabContents(prefab);
                        try
                        {
                            foreach (var p in paths)
                                if (root.transform.Find(p) is { } t && t.TryGetComponent<Renderer>(out var r))
                                    r.enabled = true;
                            PrefabUtility.SaveAsPrefabAsset(root, prefab);
                        }
                        finally
                        {
                            PrefabUtility.UnloadPrefabContents(root);
                        }
                    };
                    break;
                }
                default:
                    if (e.Property == "XrFoveation")
                    {
                        var type = Type.GetType(k_FoveationType);
                        var rig = AssetDatabase.LoadAssetAtPath<GameObject>(k_Rig);
                        current = rig != null && type != null && rig.GetComponent(type) != null ? "1" : "0";
                        undo = () =>
                        {
                            var root = PrefabUtility.LoadPrefabContents(k_Rig);
                            try
                            {
                                if (root.GetComponent(type) is { } c)
                                    Object.DestroyImmediate(c);
                                PrefabUtility.SaveAsPrefabAsset(root, k_Rig);
                            }
                            finally
                            {
                                PrefabUtility.UnloadPrefabContents(root);
                            }
                        };
                        break;
                    }
                    // Settings fields: Target = "guid:objectName", Property = "f1|f2", values "v1|v2".
                    var target = SettingsObject(e.Target);
                    if (target == null)
                        return "ERREUR réglage introuvable : " + e.Target;
                    var fields = e.Property.Split('|');
                    current = ReadFields(target, fields);
                    undo = () => WriteFields(target, fields, e.OldValue.Split('|'));
                    break;
            }
            var check = log.CanRevert(entryId, current);
            if (check != RevertCheck.Ok)
                return OptimisationJournal.Describe(check);
            undo();
            AssetDatabase.SaveAssets();
            log.MarkReverted(entryId);
            OptimisationJournal.Save(log);
            return $"OK annulé : {e.Action} ({e.Date})";
        }

        // ------------------------------------------------------------------------------------------------ fields

        static string SetFields(string xpId, string action, Object target, string[] fields, string[] values)
        {
            if (target == null)
                return "ERREUR réglage introuvable";
            var old = ReadFields(target, fields);
            var wanted = string.Join("|", values);
            if (old == wanted)
                return "OK déjà réglé";
            WriteFields(target, fields, values);
            AssetDatabase.SaveAssets();
            var log = OptimisationJournal.Load();
            var path = AssetDatabase.GetAssetPath(target);
            var e = log.Add(xpId, action, $"{AssetDatabase.AssetPathToGUID(path)}:{target.name}", string.Join("|", fields), old, ReadFields(target, fields));
            OptimisationJournal.Save(log);
            return $"OK {action} appliqué (Kit — toutes les XP, entrée {e.Id})";
        }

        static Object SettingsObject(string target)
        {
            var split = target.IndexOf(':');
            var path = AssetDatabase.GUIDToAssetPath(target.Substring(0, split));
            var name = target.Substring(split + 1);
            return AssetDatabase.LoadAllAssetsAtPath(path).FirstOrDefault(o => o != null && o.name == name);
        }

        static string ReadFields(Object target, string[] fields)
        {
            var so = new SerializedObject(target);
            return string.Join("|", fields.Select(f =>
            {
                var p = so.FindProperty(f);
                return p == null ? "?" : p.propertyType switch
                {
                    SerializedPropertyType.Boolean => p.boolValue ? "1" : "0",
                    SerializedPropertyType.Float => p.floatValue.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _ => p.intValue.ToString(),
                };
            }));
        }

        static void WriteFields(Object target, string[] fields, string[] values)
        {
            var so = new SerializedObject(target);
            for (var i = 0; i < fields.Length; i++)
            {
                var p = so.FindProperty(fields[i]);
                if (p == null)
                    continue;
                switch (p.propertyType)
                {
                    case SerializedPropertyType.Boolean: p.boolValue = values[i] == "1"; break;
                    case SerializedPropertyType.Float: p.floatValue = float.Parse(values[i], System.Globalization.CultureInfo.InvariantCulture); break;
                    default: p.intValue = int.Parse(values[i]); break;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }
    }
}
