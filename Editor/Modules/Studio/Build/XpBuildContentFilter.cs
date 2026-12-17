using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Le temps d'un build d'XP, écarte le contenu embarqué <b>par défaut dans tout APK</b> qui appartient à une autre XP :
    /// <list type="bullet">
    /// <item>les groupes Addressables nommés <c>&lt;AutreXp&gt;-…</c> (ex. <c>Experis-Videos360</c>, ~2 Go) : exclus du build,
    /// et le contenu Addressables déjà construit est nettoyé pour être reconstruit sans eux ;</item>
    /// <item>les dossiers <c>Assets/StreamingAssets/&lt;AutreXp&gt;</c> (copiés tels quels dans l'APK) : déplacés dans
    /// <c>Library/XpBuildStash</c> puis remis.</item>
    /// </list>
    /// Tout est restauré à la fin (<see cref="Dispose"/>) et, si l'Editor a planté pendant un build, à son prochain
    /// chargement (<see cref="RestoreStash"/>). Convention : un contenu propre à une XP porte son id en préfixe
    /// (groupe Addressables) ou en nom de dossier (StreamingAssets) ; le reste est commun et toujours embarqué.
    /// </summary>
    public sealed class XpBuildContentFilter : IDisposable
    {
        const string k_StreamingAssets = "Assets/StreamingAssets";
        const string k_Stash = "Library/XpBuildStash/StreamingAssets";

        readonly List<BundledAssetGroupSchema> m_Excluded = new List<BundledAssetGroupSchema>();
        public readonly List<string> Report = new List<string>();

        /// <param name="keepStreamingAssets">XP dont les StreamingAssets restent dans l'APK (APK unique : ses XP en
        /// données lisent leurs fichiers StreamingAssets, ex. vidéos des pôles d'Experis).</param>
        public XpBuildContentFilter(string id, ICollection<string> keepStreamingAssets = null)
        {
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings != null) EmbedOwnTables(settings, id);

            var others = OtherXpIds(id);
            if (others.Count == 0) { LogReport(id); return; }

            if (settings != null)
            {
                foreach (var group in settings.groups)
                {
                    if (group == null || !BelongsTo(group.Name, others)) continue;
                    var schema = group.GetSchema<BundledAssetGroupSchema>();
                    if (schema == null || !schema.IncludeInBuild) continue;
                    schema.IncludeInBuild = false;
                    m_Excluded.Add(schema);
                    Report.Add($"Addressables « {group.Name} » écarté");
                }
                // Sans ça, les bundles déjà construits des autres XP restent dans Library et partent dans l'APK.
                if (m_Excluded.Count > 0 || m_TempGroup != null) AddressableAssetSettings.CleanPlayerContent(settings.ActivePlayerDataBuilder);
            }

            if (Directory.Exists(k_StreamingAssets))
            {
                foreach (var dir in Directory.GetDirectories(k_StreamingAssets))
                {
                    var name = Path.GetFileName(dir);
                    if (!others.Contains(name)) continue;
                    if (keepStreamingAssets != null && keepStreamingAssets.Contains(name)) continue;
                    var target = Path.Combine(k_Stash, name);
                    Directory.CreateDirectory(k_Stash);
                    if (Directory.Exists(target)) continue; // reste d'un build interrompu : RestoreStash s'en charge
                    Directory.Move(dir, target);
                    if (File.Exists(dir + ".meta")) File.Move(dir + ".meta", target + ".meta");
                    Report.Add($"StreamingAssets/{name} écarté");
                }
            }
            LogReport(id);
        }

        void LogReport(string id)
        {
            foreach (var line in Report) UnityEngine.Debug.Log($"[XpBuild] {id} : {line}.");
        }

        // Tables de langues de l'XP construite, rangées dans son groupe de données (hors build, pour le Hub :
        // XpDataPublisher.MoveLocalizationTables) : le temps du build, dans un groupe local embarqué, sinon l'XP
        // seule (navigateur, APK) affiche les clés brutes (« table non chargée »).
        AddressableAssetGroup m_TempGroup;
        AddressableAssetGroup m_DataGroup;

        void EmbedOwnTables(AddressableAssetSettings settings, string id)
        {
            var data = settings.FindGroup(XpDataPublisher.GroupName(id));
            var schema = data != null ? data.GetSchema<BundledAssetGroupSchema>() : null;
            if (schema == null || schema.IncludeInBuild) return;
            var tables = data.entries.Where(e => IsLocalizationTable(e.AssetPath)).ToList();
            if (tables.Count == 0) return;
            m_DataGroup = data;
            m_TempGroup = settings.CreateGroup($"{id}-BuildTables", false, false, false, null,
                typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            var temp = m_TempGroup.GetSchema<BundledAssetGroupSchema>();
            temp.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kLocalBuildPath);
            temp.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kLocalLoadPath);
            temp.IncludeInBuild = true;
            foreach (var e in tables) settings.MoveEntry(e, m_TempGroup, false, false);
            Report.Add($"{tables.Count} table(s) de langues embarquée(s) depuis « {data.Name} »");
        }

        static bool IsLocalizationTable(string path)
        {
            for (var t = AssetDatabase.GetMainAssetTypeAtPath(path); t != null; t = t.BaseType)
                if (t.FullName is "UnityEngine.Localization.Tables.LocalizationTable" or "UnityEngine.Localization.Tables.SharedTableData")
                    return true;
            return false;
        }

        void RestoreOwnTables()
        {
            if (m_TempGroup == null) return;
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings != null && m_DataGroup != null)
                foreach (var e in m_TempGroup.entries.ToList()) settings.MoveEntry(e, m_DataGroup, false, false);
            settings?.RemoveGroup(m_TempGroup);
            m_TempGroup = null;
            AssetDatabase.SaveAssets();
        }

        public void Dispose()
        {
            RestoreOwnTables();
            foreach (var schema in m_Excluded)
            {
                if (schema == null) continue;
                schema.IncludeInBuild = true;
                EditorUtility.SetDirty(schema);
            }
            if (m_Excluded.Count > 0) AssetDatabase.SaveAssets();
            m_Excluded.Clear();
            RestoreStash();
        }

        /// <summary>Remet dans <c>Assets/StreamingAssets</c> tout ce qu'un build a mis de côté.</summary>
        public static void RestoreStash()
        {
            if (!Directory.Exists(k_Stash)) return;
            foreach (var dir in Directory.GetDirectories(k_Stash))
            {
                var name = Path.GetFileName(dir);
                var back = Path.Combine(k_StreamingAssets, name);
                if (Directory.Exists(back))
                {
                    UnityEngine.Debug.LogError($"[XpBuild] {back} existe déjà : copie mise de côté laissée dans {dir}, à vérifier.");
                    continue;
                }
                Directory.Move(dir, back);
                if (File.Exists(dir + ".meta") && !File.Exists(back + ".meta")) File.Move(dir + ".meta", back + ".meta");
            }
            if (!Directory.EnumerateFileSystemEntries(k_Stash).Any()) Directory.Delete(k_Stash);
        }

        [InitializeOnLoadMethod]
        static void RestoreAfterCrash() => EditorApplication.delayCall += () => { RestoreStash(); RestoreLeftoverTables(); };

        /// <summary>Groupe « &lt;Xp&gt;-BuildTables » laissé par un build interrompu : ses tables retournent dans « &lt;Xp&gt;-Data ».</summary>
        public static void RestoreLeftoverTables()
        {
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) return;
            foreach (var temp in settings.groups.Where(g => g != null && g.Name.EndsWith("-BuildTables")).ToList())
            {
                var id = temp.Name.Substring(0, temp.Name.Length - "-BuildTables".Length);
                var data = settings.FindGroup(XpDataPublisher.GroupName(id));
                if (data == null) continue;
                foreach (var e in temp.entries.ToList()) settings.MoveEntry(e, data, false, false);
                settings.RemoveGroup(temp);
                UnityEngine.Debug.Log($"[XpBuild] {id} : tables de langues remises dans « {data.Name} » (build interrompu).");
            }
        }

        static bool BelongsTo(string groupName, HashSet<string> ids)
        {
            var dash = groupName.IndexOf('-');
            return dash > 0 && ids.Contains(groupName.Substring(0, dash));
        }

        static HashSet<string> OtherXpIds(string id)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(XpCatalog.Root)) return ids;
            foreach (var dir in Directory.GetDirectories(XpCatalog.Root))
            {
                var name = Path.GetFileName(dir);
                if (!string.Equals(name, id, StringComparison.OrdinalIgnoreCase)) ids.Add(name);
            }
            return ids;
        }
    }
}
