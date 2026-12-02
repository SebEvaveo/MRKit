using System.Collections.Generic;

namespace UnityEngine.XR.Templates.MRTTabletopAssets
{
    /// <summary>
    /// Foveated rendering level of the headset: fewer pixels in the periphery, where the eye does not look (fixed on a
    /// Quest 3, which has no eye tracking). Needs the OpenXR « Foveated Rendering » feature and the « SRP Foveation »
    /// API on Android — the XP manager's Optimisation tab turns them on and puts this component on the kit's rig.
    /// </summary>
    public sealed class XrFoveation : MonoBehaviour
    {
        [Tooltip("0 = off, 1 = strongest. Around 0.5 the loss is not seen on a tabletop board.")]
        [SerializeField, Range(0f, 1f)] float m_Level = 0.5f;

        static readonly List<XRDisplaySubsystem> s_Displays = new();
        bool m_Applied;

        void OnEnable() => m_Applied = false;

        // The display subsystem starts after the scene: retried until it is there.
        void Update()
        {
            if (m_Applied)
                return;
            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var display in s_Displays)
            {
                if (!display.running)
                    continue;
                display.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed;
                display.foveatedRenderingLevel = m_Level;
                m_Applied = true;
            }
        }
    }
}
