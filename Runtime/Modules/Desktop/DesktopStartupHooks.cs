using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Desktop
{
    /// <summary>
    /// Variante navigateur : cache le panneau d'accueil (pas de scan, pas de réseau) et pose la caméra orbitale sur le
    /// plateau quand le contenu commence. Branché sur <see cref="StartupEvents"/>, sans que le socle voie ce module.
    /// </summary>
    static class DesktopStartupHooks
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            StartupEvents.WelcomePanelReady -= OnWelcomePanel;
            StartupEvents.WelcomePanelReady += OnWelcomePanel;
            StartupEvents.ContentStarted -= OnContentStarted;
            StartupEvents.ContentStarted += OnContentStarted;
        }

        static void OnWelcomePanel(UIDocument panel)
        {
            if (DesktopMode.FlatScreen && panel != null)
                Evaveo.MRKit.UI.MRPanelLayout.SetHidden(panel, true);   // l'accueil (scan, rôle) n'a pas lieu d'être sur écran
        }

        static void OnContentStarted(GameObject host, Transform board)
        {
            if (!DesktopMode.Active || host == null || board == null)
                return;
            var rig = Object.FindAnyObjectByType<DesktopOrbitRig>();
            if (rig == null)
                rig = host.AddComponent<DesktopOrbitRig>();
            rig.Bind(board, Camera.main);
        }
    }
}
