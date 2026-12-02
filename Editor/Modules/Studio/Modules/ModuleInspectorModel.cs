using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Editor
{
    /// <summary>One module of the sheet as the inspector shows it.</summary>
    public readonly struct ModuleSection
    {
        public readonly string ModuleId;
        public readonly string Title;
        /// <summary>True for an enabled module: its settings are drawn; false: a greyed line with « Réactiver ».</summary>
        public readonly bool ShowSettings;
        /// <summary>Index of the module in the sheet's <c>m_Modules</c>.</summary>
        public readonly int Index;

        public ModuleSection(string moduleId, string title, bool showSettings, int index)
        {
            ModuleId = moduleId;
            Title = title;
            ShowSettings = showSettings;
            Index = index;
        }
    }

    /// <summary>What the sheet's inspector (<see cref="XpDefinitionEditor"/>) draws, without drawing it.</summary>
    public static class ModuleInspectorModel
    {
        /// <summary>The sheet's own fields, drawn above the modules (none of the former flat fields moved to modules).</summary>
        public static IReadOnlyList<string> CoreFields { get; } = new[]
        {
            "m_Id", "m_DisplayName", "m_Primary", "m_Accent", "m_Background", "m_Theme", "m_Board", "m_Scene", "m_AdminPanel",
        };

        /// <summary>
        /// Champs propres de la fiche, par rubrique (page « Fiche » du Gestionnaire d'XP). Les réglages des modules n'y
        /// sont pas : ils n'apparaissent que dans l'onglet Modules (un champ, un seul endroit).
        /// </summary>
        public static IReadOnlyList<(string title, string[] fields)> CoreGroups { get; } = new[]
        {
            ("Identité", new[] { "m_Id", "m_DisplayName" }),
            ("Thème", new[] { "m_Primary", "m_Accent", "m_Background", "m_Theme" }),
            ("Contenu", new[] { "m_Board", "m_Scene", "m_AdminPanel" }),
            ("Démarrage (règles de sortie)", new[] { "m_ExitRules" }),
        };

        public static IReadOnlyList<ModuleSection> Sections(ExperienceDefinition def) => Sections(def, ModuleCatalog.Find);

        /// <summary>
        /// Enabled modules first, in the sheet's order, titled by their descriptor's display name (else their id); then
        /// the disabled ones, titled « … (désactivé) », settings hidden.
        /// </summary>
        public static IReadOnlyList<ModuleSection> Sections(ExperienceDefinition def, Func<string, ModuleDescriptor> find)
        {
            var enabled = new List<ModuleSection>();
            var disabled = new List<ModuleSection>();
            if (def == null)
                return enabled;
            for (var i = 0; i < def.Modules.Count; i++)
            {
                var config = def.Modules[i];
                if (config == null)
                    continue;
                var name = find?.Invoke(config.ModuleId)?.DisplayName;
                var title = string.IsNullOrWhiteSpace(name) ? config.ModuleId : name;
                if (config.Enabled)
                    enabled.Add(new ModuleSection(config.ModuleId, title, true, i));
                else
                    disabled.Add(new ModuleSection(config.ModuleId, title + " (désactivé)", false, i));
            }
            enabled.AddRange(disabled);
            return enabled;
        }
    }
}
