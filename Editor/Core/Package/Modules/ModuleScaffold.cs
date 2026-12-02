using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Editor.Modules
{
    /// <summary>Fichier à écrire, chemin relatif à la racine du paquet.</summary>
    public readonly struct ScaffoldFile
    {
        public readonly string RelativePath, Text;
        public ScaffoldFile(string relativePath, string text) { RelativePath = relativePath; Text = text; }
    }

    public sealed class ModuleSpec
    {
        public string Id;
        public ModuleCategory Category;
        public string PackageName;
        public string PackageMinVersion;
    }

    /// <summary>
    /// Squelette d'un nouveau module (code, asmdef, test, page de doc), logique pure. Jamais de modèle, prefab ni matériau :
    /// le descripteur est ajouté par <see cref="ModuleScaffoldWriter"/>.
    /// </summary>
    public static class ModuleScaffold
    {
        static readonly Regex k_Id = new(@"^[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)*$");

        public static readonly string[] DocSections =
            { "## À quoi ça sert", "## Réglages", "## Étapes de démarrage et sorties", "## Services", "## Paquets requis" };

        static readonly Dictionary<string, ModuleCategory> k_French = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Plateforme"] = ModuleCategory.Platform, ["Espace"] = ModuleCategory.Space, ["Multijoueur"] = ModuleCategory.Multiplayer,
            ["Interaction"] = ModuleCategory.Interaction, ["Contenu"] = ModuleCategory.Content, ["Médias"] = ModuleCategory.Media,
            ["Medias"] = ModuleCategory.Media, ["Rendu"] = ModuleCategory.Rendering, ["Outils"] = ModuleCategory.Tools,
        };

        public static bool TryParse(string id, string category, string package, out ModuleSpec spec, out string error)
        {
            spec = null; error = null;
            ModuleCategory cat;
            if (string.IsNullOrWhiteSpace(category) ||
                !(k_French.TryGetValue(category.Trim(), out cat) || Enum.TryParse(category.Trim(), true, out cat)) ||
                !Enum.IsDefined(typeof(ModuleCategory), cat))
            {
                error = $"catégorie inconnue « {category} » (Plateforme, Espace, Multijoueur, Interaction, Contenu, Médias, Rendu, Outils)";
                return false;
            }
            string name = null, version = null;
            if (!string.IsNullOrWhiteSpace(package))
            {
                var parts = package.Trim().Split('@');
                name = parts[0];
                version = parts.Length > 1 ? parts[1] : null;
            }
            spec = new ModuleSpec { Id = id?.Trim(), Category = cat, PackageName = name, PackageMinVersion = version };
            return true;
        }

        public static IReadOnlyList<string> Validate(ModuleSpec spec, IEnumerable<string> existingIds, Func<string, bool> folderExists, bool packageWritable)
        {
            var errors = new List<string>();
            if (spec.Id == null || !k_Id.IsMatch(spec.Id)) errors.Add($"id invalide « {spec.Id} » (ex. Foo ou Foo.Bar, majuscule en tête de chaque partie)");
            else if (spec.Id == "Core") errors.Add("id réservé : Core");
            if (spec.Id != null && existingIds.Contains(spec.Id)) errors.Add($"un module {spec.Id} existe déjà");
            if (spec.Id != null && folderExists($"Runtime/Modules/{spec.Id}")) errors.Add($"le dossier Runtime/Modules/{spec.Id} existe déjà");
            if (!packageWritable) errors.Add("le paquet n'est pas embarqué (mode consommation) : impossible d'y écrire");
            return errors;
        }

        public static string DefineSymbol(string id) => "MRKIT_" + id.ToUpperInvariant().Replace('.', '_');

        public static string TypePrefix(string id) => id.Replace(".", "");

        static string Json(IEnumerable<string> items) => "[" + string.Join(", ", items.Select(i => $"\"{i}\"")) + "]";

        public static IReadOnlyList<ScaffoldFile> Plan(ModuleSpec spec, string coreVersion)
        {
            var id = spec.Id;
            var prefix = TypePrefix(id);
            var ns = "Evaveo.MRKit." + id;
            var hasPackage = !string.IsNullOrEmpty(spec.PackageName);
            var symbol = DefineSymbol(id);
            var constraints = hasPackage ? new[] { symbol } : Array.Empty<string>();
            var versionDefines = hasPackage
                ? $"[\n        {{ \"name\": \"{spec.PackageName}\", \"expression\": \"{spec.PackageMinVersion ?? ""}\", \"define\": \"{symbol}\" }}\n    ]"
                : "[]";
            var runtime = $"Runtime/Modules/{id}";
            var tests = $"Tests/Editor/Modules/{id}";

            var asmdef =
$@"{{
    ""name"": ""{ns}"",
    ""rootNamespace"": ""{ns}"",
    ""references"": [""Evaveo.MRKit.Core""],
    ""includePlatforms"": [],
    ""excludePlatforms"": [],
    ""allowUnsafeCode"": false,
    ""overrideReferences"": false,
    ""precompiledReferences"": [],
    ""autoReferenced"": true,
    ""defineConstraints"": {Json(constraints)},
    ""versionDefines"": {versionDefines},
    ""noEngineReferences"": false
}}
";
            var module =
$@"using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;

namespace {ns}
{{
    /// <summary>Module {id} : services et étapes de démarrage. <c>Install</c> ne touche ni scène ni ressource.</summary>
    public sealed class {prefix}Module : IMRModule
    {{
        public string Id => ""{id}"";

        public void Install(MRContext ctx, ICollection<IStartupStep> steps)
        {{
            // Enregistrer services et étapes ici.
        }}
    }}
}}
";
            var config =
$@"using System;
using Evaveo.MRKit.Core.Modules;

namespace {ns}
{{
    /// <summary>Réglages du module {id} sur la fiche de l'XP (champs sérialisés, visibles dans l'Inspector).</summary>
    [Serializable]
    public sealed class {prefix}Config : ModuleConfig
    {{
        public override string ModuleId => ""{id}"";
        public override int CurrentVersion => 1;
        public override IMRModule CreateModule() => new {prefix}Module();
    }}
}}
";
            var testAsmdef =
$@"{{
    ""name"": ""{ns}.Tests"",
    ""rootNamespace"": ""{ns}.Tests"",
    ""references"": [""Evaveo.MRKit.Core"", ""{ns}"", ""UnityEngine.TestRunner"", ""UnityEditor.TestRunner""],
    ""includePlatforms"": [""Editor""],
    ""excludePlatforms"": [],
    ""allowUnsafeCode"": false,
    ""overrideReferences"": true,
    ""precompiledReferences"": [""nunit.framework.dll""],
    ""autoReferenced"": false,
    ""defineConstraints"": {Json(new[] { "UNITY_INCLUDE_TESTS" }.Concat(constraints))},
    ""versionDefines"": {versionDefines},
    ""noEngineReferences"": false
}}
";
            var test =
$@"using NUnit.Framework;

namespace {ns}.Tests
{{
    public class {prefix}ModuleTests
    {{
        [Test]
        public void Config_CreatesModule_WithMatchingId()
        {{
            var config = new {prefix}Config();
            Assert.AreEqual(config.ModuleId, config.CreateModule().Id);
        }}
    }}
}}
";
            var doc =
$@"# {id}

{DocSections[0]}

À décrire.

{DocSections[1]}

Champs de `{prefix}Config` sur la fiche de l'XP (aucun pour l'instant).

{DocSections[2]}

Aucune.

{DocSections[3]}

Aucun.

{DocSections[4]}

{(hasPackage ? $"`{spec.PackageName}`{(spec.PackageMinVersion != null ? " ≥ " + spec.PackageMinVersion : "")} (symbole `{symbol}`)." : "Aucun.")}

Version minimale du socle : {coreVersion}.
";
            return new[]
            {
                new ScaffoldFile($"{runtime}/{ns}.asmdef", asmdef.Replace("\r\n", "\n")),
                new ScaffoldFile($"{runtime}/{prefix}Module.cs", module.Replace("\r\n", "\n")),
                new ScaffoldFile($"{runtime}/{prefix}Config.cs", config.Replace("\r\n", "\n")),
                new ScaffoldFile($"{tests}/{ns}.Tests.asmdef", testAsmdef.Replace("\r\n", "\n")),
                new ScaffoldFile($"{tests}/{prefix}ModuleTests.cs", test.Replace("\r\n", "\n")),
                new ScaffoldFile($"Documentation~/{id}.md", doc.Replace("\r\n", "\n")),
            };
        }
    }
}
