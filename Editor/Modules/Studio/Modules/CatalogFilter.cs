using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Ce que montre le catalogue d'ajout de l'onglet Modules.</summary>
    internal static class CatalogFilter
    {
        /// <summary>
        /// Modules ajoutables : ni obsolètes ni déjà actifs (un module désactivé reste proposé, l'ajout le réactive),
        /// filtrés par catégorie et par recherche dans le nom, la description et les mots-clés (casse et accents ignorés).
        /// </summary>
        public static IReadOnlyList<ModuleDescriptor> Visible(IEnumerable<ModuleDescriptor> all, ExperienceDefinition def,
            string query, ModuleCategory? category)
        {
            var q = Fold(query);
            return (all ?? Enumerable.Empty<ModuleDescriptor>())
                .Where(d => d != null && !d.Obsolete && !IsActive(def, d.Id))
                .Where(d => category == null || d.Category == category)
                .Where(d => q.Length == 0 || Fold(string.Join(" ", new[] { d.DisplayName, d.Id, d.Description }
                    .Concat(d.Keywords ?? new string[0]))).Contains(q))
                .ToList();
        }

        /// <summary>« Ajoutera aussi : B, C » : requis (transitifs) pas encore actifs ; vide s'il n'y en a pas.</summary>
        public static string WillAlsoAdd(ModuleDescriptor d, ExperienceDefinition def)
        {
            var closure = XpModules.Closure(d.Id, out _);
            if (closure == null) return "";
            var names = closure.Skip(1).Where(r => !IsActive(def, r.Id)).Select(r => r.DisplayName ?? r.Id).ToList();
            return names.Count == 0 ? "" : "Ajoutera aussi : " + string.Join(", ", names);
        }

        /// <summary>« Installera : nom@version » : paquets Unity requis (module et requis) absents ; vide sinon.</summary>
        public static string WillInstall(ModuleDescriptor d)
        {
            var closure = XpModules.Closure(d.Id, out _) ?? new List<ModuleDescriptor> { d };
            if (closure.Count == 0 || closure[0] != d) closure.Insert(0, d);
            var missing = XpModules.MissingPackages(closure);
            return missing.Count == 0 ? "" : "Installera : " + string.Join(", ", missing);
        }

        static bool IsActive(ExperienceDefinition def, string id) =>
            def != null && def.Modules.Any(m => m != null && m.ModuleId == id && m.Enabled);

        /// <summary>Minuscules sans accents.</summary>
        internal static string Fold(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder();
            foreach (var c in text.Trim().Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
    }
}
