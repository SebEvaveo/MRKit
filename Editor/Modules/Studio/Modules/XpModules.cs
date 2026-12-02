using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Ajout, retrait réversible et réglage des modules d'une fiche ; retours « OK … » / « ERREUR … ».
    /// Ne modifie jamais la scène : seule la fiche (<c>m_Modules</c>, <c>m_ExitRules</c>) change.
    /// </summary>
    public static partial class XpModules
    {
        static IReadOnlyList<ModuleDescriptor> s_Catalog;

        /// <summary>
        /// Descripteurs connus (catalogue du projet ; remplacé dans les tests). Mis en cache : FindAssets coûte
        /// ~40 ms et l'onglet Modules le consulte par module ; le cache tombe à chaque import / suppression d'asset.
        /// </summary>
        internal static Func<IReadOnlyList<ModuleDescriptor>> Descriptors = () => s_Catalog ??= ModuleCatalog.All;

        internal static void ForgetCatalog() => s_Catalog = null;

        sealed class CatalogInvalidator : AssetPostprocessor
        {
            static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) =>
                ForgetCatalog();
        }

        /// <summary>Paquets Unity du projet (remplacé dans les tests).</summary>
        internal static IPackageGateway Packages = new PackageManagerGateway();

        internal static ModuleDescriptor Find(string id) =>
            string.IsNullOrEmpty(id) ? null : Descriptors().FirstOrDefault(d => d != null && d.Id == id);

        // ---------------------------------------------------------------- Add

        public static string Add(ExperienceDefinition def, string moduleId)
        {
            if (def == null) return "ERREUR fiche absente";
            if (PendingModuleAdd.Active) return "ERREUR une installation est déjà en cours : " + PendingModuleAdd.Describe();
            var closure = Closure(moduleId, out var unknown);
            if (unknown != null) return $"ERREUR module inconnu : {unknown}";
            var missing = MissingPackages(closure);
            if (missing.Count > 0)
            {
                // Aucune config n'est écrite avant la reprise : son type arrive avec le paquet.
                try { PendingModuleAdd.Begin(def.Id, moduleId, missing); }
                catch (Exception e) { return $"ERREUR installation : {e.Message}"; }
                return $"OK en cours : installation de {string.Join(", ", missing)} ; " +
                       $"l'ajout de {moduleId} reprendra après la recompilation";
            }
            var unresolved = closure.FirstOrDefault(d => ModuleCatalog.ConfigTypeOf(d) == null);
            if (unresolved != null) return $"ERREUR module {unresolved.Id} : type de config introuvable ({unresolved.ConfigType})";

            var so = new SerializedObject(def);
            var modules = so.FindProperty("m_Modules");
            var changed = new List<string>();
            foreach (var d in closure)
            {
                var element = ModuleConfigEditing.FindModule(so, d.Id);
                if (element != null)
                {
                    var enabled = element.FindPropertyRelative("m_Enabled");
                    if (enabled.boolValue) continue;
                    enabled.boolValue = true;
                }
                else
                {
                    modules.arraySize++;
                    modules.GetArrayElementAtIndex(modules.arraySize - 1).managedReferenceValue =
                        (ModuleConfig)Activator.CreateInstance(ModuleCatalog.ConfigTypeOf(d));
                }
                changed.Add(d.Id);
            }
            if (changed.Count == 0) return $"OK déjà actif : {moduleId}";
            Apply(so, def, $"Ajouter le module {moduleId}");
            var also = changed.Where(id => id != moduleId).ToList();
            return $"OK ajouté : {moduleId}" + (also.Count > 0 ? $" (+ requis : {string.Join(", ", also)})" : "");
        }

        /// <summary>Le module et ses requis (transitifs, cycles tolérés), le module en tête ; null + id fautif sinon.</summary>
        internal static List<ModuleDescriptor> Closure(string moduleId, out string unknown)
        {
            var result = new List<ModuleDescriptor>();
            var seen = new HashSet<string>();
            var queue = new Queue<string>();
            queue.Enqueue(moduleId);
            unknown = null;
            while (queue.Count > 0)
            {
                var id = queue.Dequeue();
                if (!seen.Add(id)) continue;
                var d = Find(id);
                if (d == null || d.Obsolete)
                {
                    unknown = id;
                    return null;
                }
                result.Add(d);
                foreach (var r in d.RequiredModules ?? Array.Empty<string>())
                    if (!string.IsNullOrEmpty(r)) queue.Enqueue(r);
            }
            return result;
        }

        /// <summary>« nom@minVersion » (ou « nom ») des paquets requis absents, sans doublon.</summary>
        internal static List<string> MissingPackages(IEnumerable<ModuleDescriptor> descriptors) =>
            descriptors.SelectMany(d => d.RequiredPackages ?? Array.Empty<PackageRequirement>())
                .Where(p => !string.IsNullOrEmpty(p.Name) && !Packages.IsInstalled(p.Name, p.MinVersion))
                .Select(PackageId).Distinct().ToList();

        internal static string PackageId(PackageRequirement p) =>
            string.IsNullOrEmpty(p.MinVersion) ? p.Name : $"{p.Name}@{p.MinVersion}";

        // ---------------------------------------------------------------- Remove

        public static string Remove(ExperienceDefinition def, string moduleId, bool deleteSettings)
        {
            if (def == null) return "ERREUR fiche absente";
            if (!def.Modules.Any(m => m != null && m.ModuleId == moduleId))
                return $"ERREUR module absent de la fiche : {moduleId}";
            var warnings = WhatBreaks(def, moduleId);
            var targets = new List<string> { moduleId };
            targets.AddRange(Dependents(def, moduleId));
            var so = new SerializedObject(def);
            if (deleteSettings)
            {
                var steps = new HashSet<string>(targets.SelectMany(id => StepIdsOf(def.Modules.FirstOrDefault(m => m != null && m.ModuleId == id))));
                var modules = so.FindProperty("m_Modules");
                for (var i = modules.arraySize - 1; i >= 0; i--)
                    if (modules.GetArrayElementAtIndex(i).managedReferenceValue is ModuleConfig c && targets.Contains(c.ModuleId))
                        DeleteAt(modules, i);
                var rules = so.FindProperty("m_ExitRules");
                for (var i = rules.arraySize - 1; i >= 0; i--)
                    if (steps.Contains(rules.GetArrayElementAtIndex(i).FindPropertyRelative("StepId").stringValue))
                        DeleteAt(rules, i);
            }
            else
            {
                foreach (var id in targets)
                    ModuleConfigEditing.FindModule(so, id).FindPropertyRelative("m_Enabled").boolValue = false;
            }
            Apply(so, def, $"Retirer le module {moduleId}");
            var dependents = targets.Skip(1).ToList();
            var text = $"OK retiré : {moduleId}" + (dependents.Count > 0 ? $" (+ dépendants : {string.Join(", ", dependents)})" : "")
                       + (deleteSettings ? " ; réglages supprimés" : "");
            foreach (var w in warnings.Where(w => w.StartsWith("code de l'XP")))
                text += "\nattention : " + w;
            return text;
        }

        static void DeleteAt(SerializedProperty array, int index)
        {
            var size = array.arraySize;
            array.DeleteArrayElementAtIndex(index);
            if (array.arraySize == size) array.DeleteArrayElementAtIndex(index);
        }

        /// <summary>Modules actifs de la fiche qui requièrent celui-ci, directement ou non, dans l'ordre de la fiche.</summary>
        internal static List<string> Dependents(ExperienceDefinition def, string moduleId)
        {
            var set = new HashSet<string> { moduleId };
            var active = def.Modules.Where(m => m != null && m.Enabled && m.ModuleId != moduleId).Select(m => m.ModuleId).ToList();
            bool grew;
            do
            {
                grew = false;
                foreach (var id in active)
                {
                    if (set.Contains(id)) continue;
                    var d = Find(id);
                    if (d?.RequiredModules != null && d.RequiredModules.Any(set.Contains))
                        grew = set.Add(id) | grew;
                }
            } while (grew);
            return active.Where(set.Contains).ToList();
        }

        /// <summary>
        /// Ce que le retrait casse : modules actifs dépendants (« module X requiert … ») et assemblies de l'XP
        /// qui référencent celle du module (« code de l'XP : A utilise B »).
        /// </summary>
        internal static IReadOnlyList<string> WhatBreaks(ExperienceDefinition def, string moduleId)
        {
            var lines = Dependents(def, moduleId).Select(id => $"module {id} requiert {moduleId}").ToList();
            var type = ModuleCatalog.ConfigTypeOf(Find(moduleId)) ??
                       def.Modules.FirstOrDefault(m => m != null && m.ModuleId == moduleId)?.GetType();
            if (type == null) return lines;
            var moduleAsm = type.Assembly.GetName().Name;
            var asmPath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(moduleAsm);
            var guid = string.IsNullOrEmpty(asmPath) ? null : "GUID:" + AssetDatabase.AssetPathToGUID(asmPath);
            var folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(def));
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return lines;
            foreach (var file in Directory.GetFiles(folder, "*.asmdef", SearchOption.AllDirectories))
            {
                AsmdefJson json;
                try { json = JsonUtility.FromJson<AsmdefJson>(File.ReadAllText(file)); }
                catch (Exception) { continue; }
                if (json?.references == null) continue;
                if (json.references.Any(r => r == moduleAsm || (guid != null && r == guid)))
                    lines.Add($"code de l'XP : {json.name} utilise {moduleAsm}");
            }
            return lines;
        }

        [Serializable]
        sealed class AsmdefJson
        {
            public string name;
            public string[] references;
        }

        /// <summary>Ids des étapes qu'apporte la config (Install sur un contexte neuf), vide si elle échoue.</summary>
        internal static IEnumerable<string> StepIdsOf(ModuleConfig config)
        {
            if (config == null) return Array.Empty<string>();
            return StartupPreview.Install(null, new[] { config }, null).Select(o => o.step.Id).ToList();
        }

        // ---------------------------------------------------------------- Set

        public static string Set(ExperienceDefinition def, string moduleId, string field, string value)
        {
            if (def == null) return "ERREUR fiche absente";
            var so = new SerializedObject(def);
            var element = ModuleConfigEditing.FindModule(so, moduleId);
            if (element == null) return $"ERREUR module absent de la fiche : {moduleId}";
            var prop = string.IsNullOrEmpty(field) ? null : element.FindPropertyRelative(field);
            if (prop == null) return $"ERREUR {moduleId}.{field} : champ inconnu";
            var name = $"{moduleId}.{field}";
            value ??= "";
            switch (prop.propertyType)
            {
                case SerializedPropertyType.Integer:
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
                        return $"ERREUR {name} attend un entier";
                    prop.intValue = i;
                    break;
                case SerializedPropertyType.Float:
                    if (value.Contains(",") || !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f))
                        return $"ERREUR {name} attend un nombre (point décimal)";
                    prop.floatValue = f;
                    break;
                case SerializedPropertyType.Boolean:
                    if (!bool.TryParse(value, out var b)) return $"ERREUR {name} attend true ou false";
                    prop.boolValue = b;
                    break;
                case SerializedPropertyType.String:
                    prop.stringValue = value;
                    break;
                case SerializedPropertyType.Enum:
                    var index = Array.FindIndex(prop.enumNames, n => string.Equals(n, value, StringComparison.OrdinalIgnoreCase));
                    if (index < 0) return $"ERREUR {name} attend une valeur parmi : {string.Join(", ", prop.enumNames)}";
                    prop.enumValueIndex = index;
                    break;
                case SerializedPropertyType.ObjectReference:
                    if (value.Length == 0) prop.objectReferenceValue = null;
                    else
                    {
                        var asset = AssetDatabase.LoadMainAssetAtPath(value);
                        if (asset == null) return $"ERREUR {name} attend un chemin d'asset existant ({value} introuvable)";
                        prop.objectReferenceValue = asset;
                        if (prop.objectReferenceValue != asset)
                            return $"ERREUR {name} attend un asset de type {prop.type} ({value} : {asset.GetType().Name})";
                    }
                    break;
                default:
                    return $"ERREUR {name} attend un type non pris en charge en ligne de commande ({prop.propertyType})";
            }
            Apply(so, def, $"Régler {name}");
            return $"OK {name} = {value}";
        }

        // ---------------------------------------------------------------- commun

        static void Apply(SerializedObject so, ExperienceDefinition def, string undoName)
        {
            Undo.RecordObject(def, undoName);
            so.ApplyModifiedProperties();
            Save(def);
        }

        internal static void Save(ExperienceDefinition def)
        {
            EditorUtility.SetDirty(def);
            if (AssetDatabase.Contains(def)) AssetDatabase.SaveAssetIfDirty(def);
        }
    }
}
