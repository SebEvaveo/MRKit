using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Puts an XP's look (its <c>ExperienceDefinition.Theme</c>) on Kit panels created at runtime (story cards, tutorial…), as
    /// <c>XpBootstrap</c> does for its welcome panel: each document gets a copy of its panel settings with the theme, the
    /// Kit's shared assets are never written.
    /// </summary>
    public static class MRThemes
    {
        /// <summary>
        /// <paramref name="theme"/> on every <see cref="UIDocument"/> under <paramref name="root"/> (inactive ones
        /// included). Null theme or root: nothing. Best called before the panels are first shown.
        /// </summary>
        public static void Apply(GameObject root, ThemeStyleSheet theme)
        {
            if (root == null || theme == null)
                return;
            foreach (var document in root.GetComponentsInChildren<UIDocument>(true))
            {
                if (document.panelSettings == null || document.panelSettings.themeStyleSheet == theme)
                    continue;
                var settings = Object.Instantiate(document.panelSettings);
                settings.name = document.panelSettings.name + " (" + theme.name + ")";
                settings.themeStyleSheet = theme;
                document.panelSettings = settings;
            }
        }
    }
}
