namespace Evaveo.MRKit.Desktop
{
    /// <summary>
    /// Desktop (WebGL) variant of an XP: no headset, no scan, no network. The board is shown in front of an orbit
    /// camera and the mouse points / clicks the points of interest and the panel keys (<see cref="DesktopOrbitRig"/>).
    /// Active in a WebGL build, and in the Editor when the active build target is WebGL (same define).
    /// </summary>
    public static class DesktopMode
    {
        /// <summary>Forces the desktop variant (tests, Editor play without switching target).</summary>
        public static bool Forced;

        public static bool Active =>
#if UNITY_WEBGL
            true;
#else
            Forced;
#endif

        /// <summary>
        /// Panneaux à plat sur l'écran (PC, navigateur, téléphone) plutôt que posés dans la scène : ce que
        /// <c>DesktopScreenUI</c> et les modules qui rangent leurs panneaux regardent.
        /// </summary>
        public static bool FlatScreen => Active || Evaveo.MRKit.Phone.PhoneMode.Active;
    }
}
