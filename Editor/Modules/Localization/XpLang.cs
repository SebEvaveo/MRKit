using System.Linq;
using System.Text;
using Evaveo.MRKit.Localization;
using Evaveo.MRKit.Localization.Editor;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Langues en ligne de commande (<c>unity command eval 'Evaveo.MRKit.Editor.XpLang.Languages()'</c>), retours
    /// « OK … » / « ERREUR … ». Langues du projet (= ses locales) : <see cref="Languages"/>, <see cref="AddLanguage"/>,
    /// <see cref="RemoveLanguage"/>, <see cref="MoveLanguagesToProject"/> ; langues d'une XP (fiche, module Localization) :
    /// <see cref="Xp"/>, <see cref="SetXp"/>, <see cref="MissingKeys"/>.
    /// </summary>
    public static class XpLang
    {
        /// <summary>« OK n langues (source xx) » puis « code | nom | ltr/rtl | tables ».</summary>
        public static string Languages()
        {
            var codes = LocLanguages.Codes;
            var sb = new StringBuilder($"OK {codes.Count} langues (source {LocLanguages.Source}, dossier {LocLanguages.Folder})");
            foreach (var code in codes)
            {
                var locale = LocLanguages.Find(code);
                var meta = locale != null ? locale.Metadata.GetMetadata<KitLanguage>() : null;
                var name = !string.IsNullOrEmpty(meta?.NativeName) ? meta.NativeName : LocRules.NativeName(code);
                var rtl = meta?.RightToLeft ?? LocRules.IsRtl(code);
                sb.Append($"\n{code} | {name} | {(rtl ? "rtl" : "ltr")}");
            }
            return sb.ToString();
        }

        /// <summary>Ajoute une langue au projet (locale, tables de toutes les collections ; colonne du Sheet à la poussée).</summary>
        public static string AddLanguage(string code, string nativeName = null, bool? rightToLeft = null) =>
            LocLanguages.Add(code, nativeName, rightToLeft);

        /// <summary>Retire une langue du projet (tables et locale supprimées ; la source ne peut pas l'être).</summary>
        public static string RemoveLanguage(string code) => LocLanguages.Remove(code);

        /// <summary>Déplace réglages et locales encore dans le paquet vers le dossier des langues du projet.</summary>
        public static string MoveLanguagesToProject() => LocLanguages.MoveToProject();

        /// <summary>Profil de langues de l'XP : proposées, écriture, défaut, mode, chaîne de chaque langue.</summary>
        public static string Xp(string id)
        {
            var def = XpCatalog.Find(id);
            if (def == null) return $"ERREUR XP introuvable : {id}";
            var config = LocReport.ConfigOf(def);
            if (config == null) return $"ERREUR {id} : pas de module Localization (XpCli.AddModule(\"{id}\", \"Localization\"))";
            var (offered, chainOf) = LocReport.ProfileOf(def);
            var sb = new StringBuilder($"OK {id} : langues {string.Join(", ", offered)} ; écriture « {Or(config.AuthoredLanguage, LocLanguages.Source + " (source)")} »" +
                                       $" ; défaut « {Or(config.DefaultLanguage, "—")} » ; mode {config.Mode}");
            foreach (var code in offered)
                sb.Append($"\n{code} : {string.Join(" → ", chainOf(code))} → clé");
            return sb.ToString();
        }

        /// <summary>
        /// Règle un champ de langue de la fiche : <c>languages</c> (« fr, en » ; vide = toutes), <c>authored</c>,
        /// <c>default</c>, <c>mode</c> (Choice | Forced | System), <c>fallback</c> (« en, fr »).
        /// </summary>
        public static string SetXp(string id, string field, string value)
        {
            var name = (field ?? "").Trim().ToLowerInvariant() switch
            {
                "languages" or "langues" => "m_Languages",
                "authored" or "ecriture" or "écriture" => "m_AuthoredLanguage",
                "default" or "defaut" or "défaut" => "m_DefaultLanguage",
                "mode" => "m_Mode",
                "fallback" or "repli" => "m_Fallback",
                _ => null,
            };
            if (name == null) return $"ERREUR champ inconnu « {field} » (languages, authored, default, mode, fallback)";
            return XpCli.SetModule(id, LocalizationConfig.Id, name, value);
        }

        /// <summary>Rapport des textes manquants de l'XP, par langue proposée, avec la langue affichée à la place.</summary>
        public static string MissingKeys(string id)
        {
            var def = XpCatalog.Find(id);
            if (def == null) return $"ERREUR XP introuvable : {id}";
            var report = LocReport.Of(def);
            var holes = report.ShownAsKey.Count();
            return (holes == 0 ? $"OK {id} : aucun texte affiché par sa clé" : $"ERREUR {id} : {holes} texte(s) affiché(s) par leur clé")
                   + "\n" + report.Describe(50);
        }

        static string Or(string a, string b) => string.IsNullOrEmpty(a) ? b : a;
    }
}
