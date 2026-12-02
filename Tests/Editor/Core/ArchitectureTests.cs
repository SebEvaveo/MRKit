using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Core.Tests
{
    /// <summary>
    /// Règles de dépendance entre assemblies du Kit (spec paquet MR, 5.6). Lit les fichiers .asmdef.
    /// Un lien Kit → Kit doit être permis par l'arbre autorisé, déclaré dans <see cref="ModuleGraph"/> (dépendances de
    /// module de la spec 5.4). Plus aucune dette tolérée depuis la fin du plan paquet MR 5.
    /// </summary>
    public class ArchitectureTests
    {
        const string k_Core = "Evaveo.MRKit.Core";
        static readonly string[] k_AlwaysAllowed = { k_Core, "Evaveo.MRKit.Permissions" };
        static readonly string[] k_InnerSuffixes = { ".Editor", ".Unity", ".Android" };

        [Serializable]
        class AsmdefJson
        {
            public string name;
            public string[] references;
        }

        sealed class Asmdef
        {
            public string Name;
            public string[] References;
        }

        static List<Asmdef> Load(string root, bool includeTests)
        {
            var result = new List<Asmdef>();
            if (!Directory.Exists(root)) return result;
            foreach (var path in Directory.GetFiles(root, "*.asmdef", SearchOption.AllDirectories))
            {
                var json = JsonUtility.FromJson<AsmdefJson>(File.ReadAllText(path));
                if (json == null || string.IsNullOrEmpty(json.name)) continue;
                if (!includeTests && json.name.Contains(".Tests")) continue;
                result.Add(new Asmdef
                {
                    Name = json.name,
                    References = (json.references ?? Array.Empty<string>()).Select(Resolve).Where(r => r != null).ToArray(),
                });
            }
            return result;
        }

        static string Resolve(string reference)
        {
            if (string.IsNullOrEmpty(reference)) return null;
            if (!reference.StartsWith("GUID:", StringComparison.Ordinal)) return reference;
            var path = AssetDatabase.GUIDToAssetPath(reference.Substring(5));
            if (string.IsNullOrEmpty(path)) return reference;
            var json = JsonUtility.FromJson<AsmdefJson>(File.ReadAllText(path));
            return json?.name ?? reference;
        }

        static List<Asmdef> Kit() => Load("Packages/com.evaveo.mrkit", includeTests: false);

        static IEnumerable<(string from, string to)> KitLinks()
        {
            var kit = Kit();
            var names = new HashSet<string>(kit.Select(a => a.Name));
            return kit.SelectMany(a => a.References.Where(names.Contains).Where(r => r != a.Name).Distinct()
                .Select(r => (a.Name, r)));
        }

        static bool IsAllowed(string from, string to) =>
            k_AlwaysAllowed.Contains(to) || k_InnerSuffixes.Any(s => from == to + s);

        static string Lines(IEnumerable<(string from, string to)> edges) =>
            string.Join("\n", edges.Select(e => $"{e.from} -> {e.to}"));

        [Test]
        public void Core_References_NoGodModeAssembly()
        {
            var core = Kit().Single(a => a.Name == k_Core);
            var bad = core.References.Where(r => r.StartsWith("GodMode.", StringComparison.Ordinal)).ToList();
            Assert.IsEmpty(bad, "Le socle ne doit référencer aucun assembly GodMode.* :\n" + string.Join("\n", bad));
        }

        [Test]
        public void Kit_References_NoXpOrArtAssembly()
        {
            var forbidden = new HashSet<string>(Load("Assets/XPs", true).Concat(Load("Assets/_Art", true)).Select(a => a.Name));
            var bad = Kit().SelectMany(a => a.References.Where(forbidden.Contains).Select(r => (a.Name, r))).ToList();
            Assert.IsEmpty(bad, "Le Kit référence des assemblies d'XP ou d'art :\n" + Lines(bad));
        }

        [Test]
        public void Kit_Links_FollowModuleGraph()
        {
            var bad = KitLinks().Where(e => !IsAllowed(e.from, e.to) && !ModuleGraph.Permits(e.from, e.to))
                .OrderBy(e => e.from).ThenBy(e => e.to).ToList();
            Assert.IsEmpty(bad, "Liens Kit → Kit hors graphe des modules :\n" + Lines(bad));
        }

        // ---------------------------------------------------------------- assets du Kit → art de projet

        static readonly string[] k_AssetExtensions = { ".prefab", ".unity", ".mat", ".asset", ".uxml", ".uss" };
        static readonly System.Text.RegularExpressions.Regex k_Guid = new("guid: ?([0-9a-f]{32})");

        /// <summary>(asset du Kit, asset d'XP ou d'art qu'il référence par GUID).</summary>
        static List<(string kitAsset, string target)> ArtLeaks()
        {
            var foreign = new Dictionary<string, string>();
            foreach (var root in new[] { "Assets/_Art", "Assets/XPs" })
            {
                if (!Directory.Exists(root)) continue;
                foreach (var meta in Directory.EnumerateFiles(root, "*.meta", SearchOption.AllDirectories))
                {
                    using var reader = new StreamReader(meta);
                    for (var i = 0; i < 3; i++)
                    {
                        var line = reader.ReadLine();
                        if (line == null) break;
                        if (!line.StartsWith("guid: ", StringComparison.Ordinal)) continue;
                        foreign[line.Substring(6).Trim()] = meta.Substring(0, meta.Length - 5).Replace('\\', '/');
                        break;
                    }
                }
            }
            var leaks = new List<(string, string)>();
            foreach (var file in Directory.EnumerateFiles("Packages/com.evaveo.mrkit", "*", SearchOption.AllDirectories)
                         .Where(f => k_AssetExtensions.Contains(Path.GetExtension(f))))
            {
                var path = file.Replace('\\', '/');
                foreach (var target in k_Guid.Matches(File.ReadAllText(path)).Cast<System.Text.RegularExpressions.Match>()
                             .Select(m => m.Groups[1].Value).Distinct().Where(foreign.ContainsKey).Select(g => foreign[g]))
                    leaks.Add((path, target));
            }
            return leaks;
        }

        [Test]
        public void KnownArtDebt_IsEmpty()
        {
            var bad = ArtLeaks().ToList();
            Assert.IsEmpty(bad, "Assets du Kit qui pointent vers une XP ou l'art de projet :\n" + Lines(bad));
        }

        // ---------------------------------------------------------------- secrets du serveur de build

        static readonly string[] k_TextExtensions = { ".cs", ".asset", ".json", ".md", ".txt", ".uxml", ".uss", ".asmdef", ".prefab", ".unity", ".ps1", ".sh", ".yml", ".yaml", ".xml" };

        static readonly (string name, System.Text.RegularExpressions.Regex regex)[] k_Secrets =
        {
            ("token", new System.Text.RegularExpressions.Regex(@"Bearer\s+[A-Za-z0-9]{16,}")),
            ("ip", new System.Text.RegularExpressions.Regex(@"\b(192\.168|10\.\d+|172\.(1[6-9]|2\d|3[01]))\.\d+\.\d+\b")),
            ("port", new System.Text.RegularExpressions.Regex(@"\b8420\b")),
            ("host", new System.Text.RegularExpressions.Regex(@"""https?://evaveo")),
        };

        static List<(string file, string secret)> Secrets() =>
            Directory.EnumerateFiles("Packages/com.evaveo.mrkit", "*", SearchOption.AllDirectories)
                .Where(f => k_TextExtensions.Contains(Path.GetExtension(f)))
                .Where(f => Path.GetFileName(f) != "ArchitectureTests.cs" && Path.GetFileName(f) != "Check-Secrets.ps1")   // les motifs eux-mêmes
                .Where(f => !f.Replace('\\', '/').Contains("/.git/"))
                .SelectMany(f =>
                {
                    var text = File.ReadAllText(f);
                    var path = f.Replace('\\', '/');
                    return k_Secrets.Where(s => s.regex.IsMatch(text)).Select(s => (path, s.name));
                })
                .ToList();

        [Test]
        public void Kit_ContainsNoBuildServerSecret()
        {
            var bad = Secrets().ToList();
            Assert.IsEmpty(bad, "Secrets ou hôtes du serveur de build dans le Kit :\n" + Lines(bad));
        }

        /// <summary>
        /// Assets tiers livrés dans le paquet : leurs assemblies ne portent pas le nom des exemples Unity (un projet qui
        /// importe lui-même les exemples XRI / XR Hands ne compilerait plus), et aucun script n'importe d'exemple tout seul.
        /// </summary>
        [Test]
        public void ThirdParty_DoesNotCollideWithUnitySamples()
        {
            var root = Path.Combine(MRKitPaths.Root, "Runtime/Core/Rig/ThirdParty");
            var badNames = Directory.EnumerateFiles(root, "*.asmdef", SearchOption.AllDirectories)
                .Where(f => !System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"""name""\s*:\s*""Evaveo\.MRKit\."))
                .Select(f => f.Replace('\\', '/')).ToList();
            Assert.IsEmpty(badNames, "Assemblies tierces au nom d'un exemple Unity :\n" + string.Join("\n", badNames));
            var importers = Directory.EnumerateFiles(MRKitPaths.Root, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith("ArchitectureTests.cs"))
                .Where(f => { var t = File.ReadAllText(f); return t.Contains("Sample.FindByPackage") && t.Contains(".Import("); })
                .Select(f => f.Replace('\\', '/')).ToList();
            Assert.IsEmpty(importers, "Scripts qui importent des exemples d'autres paquets :\n" + string.Join("\n", importers));
        }

        /// <summary>Le paquet ne vise aucun chemin du projet GodMode (plan paquet MR 6, tâche 3).</summary>
        [Test]
        public void Package_HasNoHardcodedProjectPath()
        {
            var bad = Directory.EnumerateFiles("Packages/com.evaveo.mrkit", "*.cs", SearchOption.AllDirectories)
                .Select(f => f.Replace('\\', '/'))
                .Where(f => !f.EndsWith("/ArchitectureTests.cs"))   // contient les motifs cherchés
                .Where(f => { var t = File.ReadAllText(f); return t.Contains("\"Assets/Kit") || t.Contains("\"Assets/_Art")
                    || (!f.Contains("/Studio/") && t.Contains("\"Assets/XPs")); })
                .ToList();
            Assert.IsEmpty(bad, "Chemins du projet écrits en dur dans le paquet :\n" + string.Join("\n", bad));
        }

        [Test]
        public void KnownDebt_IsEmpty()
        {
            var bad = KitLinks().Where(e => !IsAllowed(e.from, e.to) && !ModuleGraph.Permits(e.from, e.to)).ToList();
            Assert.IsEmpty(bad, "Dette de dépendances : liens à contresens du découpage en modules :\n" + Lines(bad));
        }
    }
}
