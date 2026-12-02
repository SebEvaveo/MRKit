using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// A block of tools an optional module adds to a tab of the XP manager (ex. the Evabox bridge,
    /// <c>Packages/com.evaveo.mrkit/Runtime/Modules/Evabox</c>). Found by type, so the module's assembly can exist or not without the Kit referencing
    /// it: the Kit only knows this interface. <see cref="IXpTab.Build"/> gets the section's own (empty) box.
    /// </summary>
    public interface IXpToolSection : IXpTab
    {
        /// <summary>Which tab: <see cref="XpToolSections.Optimisation"/> or <see cref="XpToolSections.Lighting"/>.</summary>
        string Tab { get; }

        /// <summary>Title shown above the section.</summary>
        string Title { get; }

        /// <summary>Sections of one tab are shown by increasing order.</summary>
        int Order { get; }
    }

    /// <summary>A tab that wants added sections somewhere else than at its end (ex. above its journal).</summary>
    public interface IXpSectionHost
    {
        /// <summary><see cref="XpToolSections.Optimisation"/> or <see cref="XpToolSections.Lighting"/>.</summary>
        string Tab { get; }

        VisualElement SectionHost { get; }
    }

    public static class XpToolSections
    {
        public const string Optimisation = "optimisation";
        public const string Lighting = "lighting";
        public const string Build = "build";

        /// <summary>Every concrete section of the loaded assemblies, ordered.</summary>
        public static List<IXpToolSection> All() =>
            TypeCache.GetTypesDerivedFrom<IXpToolSection>()
                .Where(t => !t.IsAbstract && !t.IsInterface && t.GetConstructor(Type.EmptyTypes) != null)
                .Select(t => (IXpToolSection)Activator.CreateInstance(t))
                .OrderBy(s => s.Order)
                .ToList();
    }
}
