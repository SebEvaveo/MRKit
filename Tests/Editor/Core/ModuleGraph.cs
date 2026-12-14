using System;
using System.Collections.Generic;
using System.Linq;

namespace Evaveo.MRKit.Core.Tests
{
    /// <summary>
    /// Graphe déclaré des modules du Kit (spec paquet MR, 5.4, colonne « Dépend de ») : préfixe d'assembly → préfixes
    /// d'assemblies qu'il peut référencer. Un préfixe couvre l'assembly du même nom et ses sous-assemblies
    /// (<c>Evaveo.MRKit.Colocation.Editor</c>…). Un module peut toujours référencer le socle ; le socle ne référence
    /// aucun module, seulement ses propres assemblies dans l'ordre déclaré ici.
    /// </summary>
    public static class ModuleGraph
    {
        /// <summary>Assemblies du socle.</summary>
        public static readonly IReadOnlyCollection<string> Socle = new[]
        {
            "Evaveo.MRKit.Core", "Evaveo.MRKit.Permissions", "Evaveo.MRKit.Rig", "Evaveo.MRKit.UI", "Evaveo.MRKit.Flow",
            "Evaveo.MRKit.Json",
        };

        /// <summary>Outils Editor communs (Studio) : tout <c>*.Editor</c> du Kit peut s'y brancher.</summary>
        public const string Studio = "Evaveo.MRKit.Editor";

        static readonly IReadOnlyDictionary<string, string[]> k_SocleInner = new Dictionary<string, string[]>
        {
            ["Evaveo.MRKit.Core"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Json"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Permissions"] = new[] { "Evaveo.MRKit.Core" },
            ["Evaveo.MRKit.Rig"] = new[] { "Evaveo.MRKit.Core", "Evaveo.MRKit.Permissions" },
            ["Evaveo.MRKit.UI"] = new[] { "Evaveo.MRKit.Core", "Evaveo.MRKit.Permissions", "Evaveo.MRKit.Rig" },
            ["Evaveo.MRKit.Flow"] = new[] { "Evaveo.MRKit.Core", "Evaveo.MRKit.Permissions", "Evaveo.MRKit.Rig", "Evaveo.MRKit.UI" },
        };

        public static readonly IReadOnlyDictionary<string, string[]> Allowed = new Dictionary<string, string[]>
        {
            ["Evaveo.MRKit.Platform.Meta"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Platform.Pico"] = new[] { "Evaveo.MRKit.Table" },
            ["Evaveo.MRKit.Space"] = new[] { "Evaveo.MRKit.Platform.Meta", "Evaveo.MRKit.Table" },
            ["Evaveo.MRKit.Table"] = new[] { "Evaveo.MRKit.Space" },
            ["Evaveo.MRKit.Net"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Colocation"] = new[] { "Evaveo.MRKit.Table", "Evaveo.MRKit.Net", "Evaveo.MRKit.Space" },
            ["Evaveo.MRKit.Hands"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Occlusion"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Localization"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Media"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Poi"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Lighting"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Behaviour"] = Array.Empty<string>(),
            ["Evaveo.MRKit.VR"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Desktop"] = Array.Empty<string>(),
            ["Evaveo.MRKit.Phone"] = new[] { "Evaveo.MRKit.Desktop" },   // shell téléphone : panneaux à plat du shell bureau
            ["Evaveo.MRKit.Video360"] = new[] { "Evaveo.MRKit.Media" },
            ["Evaveo.MRKit.Plateau3D"] = new[] { "Evaveo.MRKit.Plateau3D", "Evaveo.MRKit.Poi", "Evaveo.MRKit.Desktop" },   // Editor → Unity ; visite : points du Kit, banc navigateur
            ["Evaveo.MRKit.Content"] = new[] { "Evaveo.MRKit.Poi", "Evaveo.MRKit.Media", "Evaveo.MRKit.Video360" },
            ["Evaveo.MRKit.Content.Evabox"] = new[] { "Evaveo.MRKit.Content" },   // haut-parleur Evabox des guides (paquet tiers facultatif)
            ["Evaveo.MRKit.Showcase"] = new[] { "Evaveo.MRKit.Poi", "Evaveo.MRKit.Media", "Evaveo.MRKit.Table" },   // vitrine : guide des points, coupe, balayage, parois de découpe
            ["Evaveo.MRKit.Presenter"] = new[] { "Evaveo.MRKit.Localization" },   // personnage présentateur : réplique dans la langue courante
            ["Evaveo.MRKit.Diorama"] = new[] { "Evaveo.MRKit.Poi", "Evaveo.MRKit.Lighting", "Evaveo.MRKit.Content" },   // maquette animée : site découpé, véhicules, personnages, saisons
            ["Evaveo.MRKit.Studio.RemoteBuild"] = new[] { Studio },
            ["Evaveo.MRKit.Evabox.Editor"] = new[] { Studio },
        };

        public static bool IsSocle(string name) => Socle.Contains(name);

        /// <summary>Le lien <paramref name="from"/> → <paramref name="to"/> est permis par le graphe.</summary>
        public static bool Permits(string from, string to)
        {
            if (from == to || from.StartsWith(to + ".", StringComparison.Ordinal) && IsInner(from.Substring(to.Length)))
                return true;
            if (IsSocle(from)) return k_SocleInner.TryGetValue(from, out var inner) && inner.Contains(to);
            // Un module voit ses propres sous-assemblies (Colocation → Colocation.Sync).
            if (to.StartsWith(from + ".", StringComparison.Ordinal)) return true;
            // L'Editor d'un module voit ses autres sous-assemblies (Content.Editor → Content.Unity).
            if (from.EndsWith(".Editor", StringComparison.Ordinal) && to.StartsWith(from.Substring(0, from.Length - 7) + ".", StringComparison.Ordinal)
                && IsInner(to.Substring(from.Length - 7))) return true;
            if (IsSocle(to)) return true;
            if (from.EndsWith(".Editor", StringComparison.Ordinal) && to == Studio) return true;
            // Outils Editor du socle (fenêtre Paquet, générateur de module) : visibles de tout assembly Editor, dont Studio.
            if (to == "Evaveo.MRKit.Core.Editor" && (from == Studio || from.EndsWith(".Editor", StringComparison.Ordinal))) return true;
            return Allowed.Any(entry => Covers(entry.Key, from) && entry.Value.Any(target => Covers(target, to)));
        }

        static bool IsInner(string suffix) => suffix == ".Editor" || suffix == ".Unity" || suffix == ".Android";

        static bool Covers(string prefix, string name) =>
            name == prefix || name.StartsWith(prefix + ".", StringComparison.Ordinal);
    }
}
