using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Un paquet Unity requis par au moins un module, et les XP qui en ont besoin.</summary>
    internal readonly struct PackageUsage
    {
        public PackageUsage(string name, string installedVersion, IReadOnlyList<string> neededBy)
        {
            Name = name;
            InstalledVersion = installedVersion;
            NeededBy = neededBy;
        }

        public string Name { get; }
        /// <summary>null si absent du projet.</summary>
        public string InstalledVersion { get; }
        /// <summary>« xp/module » des modules activés qui le requièrent ; vide = inutilisé par toutes les XP.</summary>
        public IReadOnlyList<string> NeededBy { get; }
    }

    /// <summary>Paquets Unity des modules au niveau projet (fenêtre <see cref="ModulePackagesWindow"/>).</summary>
    internal static class ModulePackageUsage
    {
        public static IReadOnlyList<PackageUsage> Compute(IEnumerable<ModuleDescriptor> all, IEnumerable<ExperienceDefinition> xps,
            Func<string, string> installedVersion)
        {
            var descriptors = (all ?? Enumerable.Empty<ModuleDescriptor>()).Where(d => d != null).ToList();
            var fiches = (xps ?? Enumerable.Empty<ExperienceDefinition>()).Where(x => x != null).ToList();
            return descriptors
                .SelectMany(d => (d.RequiredPackages ?? Array.Empty<PackageRequirement>()).Select(p => p.Name))
                .Where(n => !string.IsNullOrEmpty(n)).Distinct().OrderBy(n => n, StringComparer.Ordinal)
                .Select(name => new PackageUsage(name, installedVersion(name),
                    fiches.SelectMany(x => x.Modules.Where(m => m != null && m.Enabled)
                            .Where(m => descriptors.Any(d => d.Id == m.ModuleId &&
                                                             (d.RequiredPackages ?? Array.Empty<PackageRequirement>()).Any(p => p.Name == name)))
                            .Select(m => $"{x.Id}/{m.ModuleId}"))
                        .ToList()))
                .ToList();
        }

        /// <summary>Chaque module, et s'il est disponible (tous ses paquets requis installés en version suffisante).</summary>
        public static IReadOnlyList<(ModuleDescriptor d, bool available)> Modules(IEnumerable<ModuleDescriptor> all,
            Func<string, string> installedVersion) =>
            (all ?? Enumerable.Empty<ModuleDescriptor>()).Where(d => d != null)
                .Select(d => (d, (d.RequiredPackages ?? Array.Empty<PackageRequirement>()).All(p =>
                {
                    if (string.IsNullOrEmpty(p.Name)) return true;
                    var v = installedVersion(p.Name);
                    return v != null && PackageManagerGateway.CompareVersions(v, p.MinVersion) >= 0;
                })))
                .ToList();
    }
}
