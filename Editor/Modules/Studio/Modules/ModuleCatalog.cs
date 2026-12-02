using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Les descripteurs de modules du projet, et leurs incohérences.</summary>
    public static class ModuleCatalog
    {
        /// <summary>Tous les descripteurs, triés par catégorie puis nom affiché.</summary>
        public static IReadOnlyList<ModuleDescriptor> All =>
            AssetDatabase.FindAssets("t:" + nameof(ModuleDescriptor))
                .Select(g => AssetDatabase.LoadAssetAtPath<ModuleDescriptor>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(d => d != null)
                .OrderBy(d => d.Category).ThenBy(d => d.DisplayName, StringComparer.Ordinal)
                .ToList();

        public static ModuleDescriptor Find(string id) =>
            string.IsNullOrEmpty(id) ? null : All.FirstOrDefault(d => d.Id == id);

        /// <summary>Classe <see cref="ModuleConfig"/> nommée par le descripteur, null si introuvable.</summary>
        public static Type ConfigTypeOf(ModuleDescriptor d)
        {
            if (d == null || string.IsNullOrEmpty(d.ConfigType)) return null;
            return TypeCache.GetTypesDerivedFrom<ModuleConfig>()
                .FirstOrDefault(t => !t.IsAbstract && t.FullName == d.ConfigType);
        }

        public static IReadOnlyList<string> Problems() => Problems(All);

        /// <summary>Une ligne « ERREUR … » par id en double, type de config introuvable ou id de config différent.</summary>
        public static IReadOnlyList<string> Problems(IEnumerable<ModuleDescriptor> descriptors)
        {
            var problems = new List<string>();
            var list = (descriptors ?? Enumerable.Empty<ModuleDescriptor>()).Where(d => d != null).ToList();
            foreach (var g in list.GroupBy(d => d.Id).Where(g => g.Count() > 1))
                problems.Add($"ERREUR module {g.Key} : {g.Count()} descripteurs ont cet id.");
            foreach (var d in list)
            {
                var type = ConfigTypeOf(d);
                if (type == null)
                {
                    problems.Add($"ERREUR module {d.Id} : type de config introuvable ({d.ConfigType}).");
                    continue;
                }
                string configId;
                try { configId = ((ModuleConfig)Activator.CreateInstance(type)).ModuleId; }
                catch (Exception e)
                {
                    problems.Add($"ERREUR module {d.Id} : {type.FullName} ne se crée pas ({e.Message}).");
                    continue;
                }
                if (configId != d.Id)
                    problems.Add($"ERREUR module {d.Id} : {type.FullName}.ModuleId vaut {configId}.");
            }
            return problems;
        }
    }

    /// <summary>Écrit les configs de la fiche par SerializedProperty, sans référencer l'assembly du module.</summary>
    public static class ModuleConfigEditing
    {
        /// <summary>Élément de <c>m_Modules</c> dont la config a cet id, null si absent.</summary>
        public static SerializedProperty FindModule(SerializedObject fiche, string moduleId)
        {
            var modules = fiche?.FindProperty("m_Modules");
            if (modules == null) return null;
            for (var i = 0; i < modules.arraySize; i++)
            {
                var element = modules.GetArrayElementAtIndex(i);
                if (element.managedReferenceValue is ModuleConfig c && c.ModuleId == moduleId) return element;
            }
            return null;
        }

        /// <summary>Config neuve (réglages par défaut) du module, null si son descripteur ou son type manque.</summary>
        public static ModuleConfig CreateConfig(string moduleId)
        {
            var type = ModuleCatalog.ConfigTypeOf(ModuleCatalog.Find(moduleId));
            return type == null ? null : (ModuleConfig)Activator.CreateInstance(type);
        }
    }
}
