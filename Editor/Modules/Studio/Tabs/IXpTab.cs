using System;
using Evaveo.MRKit.Core;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// One tab of the XP manager beyond Présentation. It fills its own root and calls the kit's static actions
    /// (« OK … » / « ERREUR … »), whose result it hands to <c>say</c> for the window's message line.
    /// </summary>
    public interface IXpTab
    {
        /// <summary>Called once with the tab's (empty) root.</summary>
        void Build(VisualElement root, Action<string> say);

        /// <summary>The selected XP changed, or the window got the focus back; <paramref name="xp"/> may be null.</summary>
        void Show(ExperienceDefinition xp);
    }
}
