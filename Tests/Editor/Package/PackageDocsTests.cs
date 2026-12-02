using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Editor.Modules;
using NUnit.Framework;
using UnityEditor;

namespace Evaveo.MRKit.Editor.Package.Tests
{
    /// <summary>Documentation du paquet : une page par module, sections exigées, version cohérente (plan paquet MR 7, tâche 3).</summary>
    public class PackageDocsTests
    {
        static ModuleDescriptor[] Descriptors() =>
            AssetDatabase.FindAssets("t:ModuleDescriptor", new[] { MRKitPaths.Root })
                .Select(g => AssetDatabase.LoadAssetAtPath<ModuleDescriptor>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(d => d != null).ToArray();

        static string Doc(ModuleDescriptor d) => Path.Combine(MRKitPaths.Root, d.DocPath ?? "");

        [Test] public void EveryDescriptor_HasExistingDocPage()
        {
            var bad = Descriptors().Where(d => string.IsNullOrEmpty(d.DocPath) || !File.Exists(Doc(d))).Select(d => d.Id).ToList();
            Assert.IsEmpty(bad, "Modules sans page de doc : " + string.Join(", ", bad));
        }

        [Test] public void EveryDocPage_HasRequiredSections()
        {
            foreach (var d in Descriptors().Where(d => File.Exists(Doc(d))))
            {
                var text = File.ReadAllText(Doc(d));
                StringAssert.StartsWith("# " + d.Id, text, d.Id);
                foreach (var h in ModuleScaffold.DocSections)
                    StringAssert.Contains(h, text, d.Id);
            }
        }

        [Test] public void ThirdPartyModules_HaveDefineConstraint()
        {
            foreach (var d in Descriptors().Where(d => d.RequiredPackages.Length > 0))
            {
                var dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(d));
                var asmdefs = Directory.GetFiles(dir, "*.asmdef", SearchOption.AllDirectories);
                Assert.IsNotEmpty(asmdefs, d.Id);
                foreach (var a in asmdefs)
                {
                    var json = File.ReadAllText(a);
                    foreach (var p in d.RequiredPackages)
                        StringAssert.Contains($"\"{p.Name}\"", json, $"{a} : versionDefines sur {p.Name}");
                    Assert.IsTrue(Regex.IsMatch(json, "\"defineConstraints\"\\s*:\\s*\\[[^\\]]*\"MRKIT_"), $"{a} : defineConstraints MRKIT_*");
                }
            }
        }

        [Test] public void PackageJson_VersionMatchesChangelogTop()
        {
            var version = Regex.Match(File.ReadAllText(Path.Combine(MRKitPaths.Root, "package.json")), "\"version\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
            var top = Regex.Match(File.ReadAllText(Path.Combine(MRKitPaths.Root, "CHANGELOG.md")), @"^## \[(\d+\.\d+\.\d+)\]", RegexOptions.Multiline).Groups[1].Value;
            Assert.AreEqual(version, top);
        }

        [Test] public void PackageJson_DeclaresThreeSamples_ThatExist()
        {
            var json = File.ReadAllText(Path.Combine(MRKitPaths.Root, "package.json"));
            if (!json.Contains("\"samples\""))
                Assert.Ignore("Exemples pas encore livrés (plan paquet MR 7, tâche 2).");
            var paths = Regex.Matches(json, "\"path\"\\s*:\\s*\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
            Assert.AreEqual(3, paths.Count);
            foreach (var p in paths) Assert.IsTrue(Directory.Exists(Path.Combine(MRKitPaths.Root, p)), p);
        }
    }
}
