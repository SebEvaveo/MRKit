using System.Linq;
using System.Text;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Modules d'une XP en ligne de commande (<c>unity command eval 'Evaveo.MRKit.Editor.XpCli.Doctor("Glade")'</c>) :
    /// enveloppes texte de <see cref="XpModules"/>, retours « OK … » / « ERREUR … ».
    /// </summary>
    public static class XpCli
    {
        static string NotFound(string id) => $"ERREUR XP introuvable : {id}";

        /// <summary>« OK id : n modules » puis « catégorie | id | vN | actif|désactivé », par catégorie.</summary>
        public static string Modules(string id)
        {
            var def = XpCatalog.Find(id);
            if (def == null) return NotFound(id);
            var lines = def.Modules.Where(m => m != null)
                .Select((m, i) => (m, i, d: XpModules.Find(m.ModuleId)))
                .OrderBy(x => x.d != null ? (int)x.d.Category : int.MaxValue).ThenBy(x => x.i)
                .Select(x => $"{(x.d != null ? x.d.Category.ToString() : "?")} | {x.m.ModuleId} | v{x.m.Version} | " +
                             (x.m.Enabled ? "actif" : "désactivé"))
                .ToList();
            return $"OK {id} : {lines.Count} modules" + string.Concat(lines.Select(l => "\n" + l));
        }

        /// <summary>
        /// Squelette d'un nouveau module dans le paquet (code, asmdef, test, page de doc, descripteur, ligne de CHANGELOG).
        /// <paramref name="package"/> facultatif : « nom » ou « nom@version » (asmdef contraint par MRKIT_&lt;ID&gt;).
        /// </summary>
        public static string NewModule(string id, string category, string package = null) =>
            Evaveo.MRKit.Editor.Modules.ModuleScaffoldWriter.Create(id, category, package);

        public static string AddModule(string id, string moduleId) => With(id, def => XpModules.Add(def, moduleId));

        /// <summary>Retrait réversible : les réglages restent sur la fiche, module désactivé.</summary>
        public static string RemoveModule(string id, string moduleId) =>
            With(id, def => XpModules.Remove(def, moduleId, deleteSettings: false));

        public static string SetModule(string id, string moduleId, string field, string value) =>
            With(id, def => XpModules.Set(def, moduleId, field, value));

        /// <summary>
        /// Supports visés par la fiche (module Studio) : « Headset », « Desktop », « Web », combinables (« Headset, Web »),
        /// ou « All ». Retourne aussi le verdict des modules sur ces supports.
        /// </summary>
        public static string SetPlatforms(string id, string platforms) => With(id, def =>
        {
            if (!System.Enum.TryParse<Core.Modules.XpPlatform>(platforms, true, out var p) || (p & Core.Modules.XpPlatform.All) == 0)
                return $"ERREUR supports « {platforms} » : Headset, Desktop, Web (combinables) ou All.";
            var build = def.Modules.OfType<Core.Modules.BuildConfig>().FirstOrDefault();
            if (build == null) return $"ERREUR {id} : pas de module Studio sur la fiche.";
            UnityEditor.Undo.RecordObject(def, "Supports");
            build.SetPlatforms(p);
            UnityEditor.EditorUtility.SetDirty(def);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(def);
            var blocked = XpModules.Supports(def).Where(s => s.Level == Core.Modules.SupportLevel.Unsupported && (p & s.Platform) != 0).ToList();
            return (blocked.Count == 0 ? $"OK {id} : supports {p}" : $"ERREUR {id} : supports {p}, {blocked.Count} module(s) injouable(s)") +
                   string.Concat(blocked.Select(s => "\n" + s));
        });

        /// <summary>« OK id : prêt » ou « ERREUR id : n problèmes » puis « module | genre | message » ; « en attente : … ».</summary>
        public static string Doctor(string id)
        {
            var def = XpCatalog.Find(id);
            if (def == null) return NotFound(id);
            var problems = XpModules.Diagnose(def).Where(i => i.Kind != ModuleIssueKind.Ready).Select(i => i.ToString()).ToList();
            var supports = XpModules.Supports(def);
            // Un module injouable sur un support visé par la fiche est un problème ; sur un support non visé, une info.
            var targets = XpModules.TargetPlatforms(def);
            problems.AddRange(supports.Where(s => s.Level == SupportLevel.Unsupported && (targets & s.Platform) != 0)
                .Select(s => s.ToString()));
            var text = new StringBuilder(problems.Count == 0
                ? $"OK {id} : prêt"
                : $"ERREUR {id} : {problems.Count} problème{(problems.Count > 1 ? "s" : "")}");
            foreach (var p in problems) text.Append('\n').Append(p);
            var scene = XpCatalog.ScenePathOf(def);
            if (!string.IsNullOrEmpty(scene) && System.IO.File.Exists(scene))
                text.Append(XpDataPublisher.OwnCodeWarning(TypeLayouts.ForScene(scene, new[] { UnityEditor.AssetDatabase.GetAssetPath(def) })));
            text.Append(XpModules.DescribeSupports(supports, targets));
            if (PendingModuleAdd.Active) text.Append("\nen attente : ").Append(PendingModuleAdd.Describe());
            return text.ToString();
        }

        static string With(string id, System.Func<ExperienceDefinition, string> action)
        {
            var def = XpCatalog.Find(id);
            return def == null ? NotFound(id) : action(def);
        }
    }
}
