using UnityEngine;
using UnityEngine.XR.OpenXR.Features.Extensions.PerformanceSettings;

namespace Evaveo.MRKit.Rig
{
    /// <summary>
    /// Asks the headset for sustained high CPU and GPU clocks (XR_EXT_performance_settings). Without a hint the Quest
    /// kept the GPU at level 2 (456 MHz) while Experis ran at 51–64 fps out of 72 (2026-11-05): late frames are
    /// reprojected, and the laser trailed behind the real hand seen in passthrough. Needs the OpenXR feature
    /// « XR Performance Settings » on Android. Retried until the runtime accepts it (the session starts after the scene).
    /// </summary>
    public sealed class XrPerformanceLevel : MonoBehaviour
    {
        [SerializeField] PerformanceLevelHint m_Cpu = PerformanceLevelHint.SustainedHigh;
        [SerializeField] PerformanceLevelHint m_Gpu = PerformanceLevelHint.SustainedHigh;

        bool m_CpuDone, m_GpuDone;
        float m_GiveUpAt;

        void OnEnable()
        {
            // Quest only: in a browser (WebGL) or the Editor there is no native OpenXR plug-in, and every call threw
            // DllNotFoundException 'UnityOpenXR' twice a frame for 30 s (2026-11-16).
            if (Application.platform != RuntimePlatform.Android)
            {
                enabled = false;
                return;
            }
            m_CpuDone = m_GpuDone = false;
            m_GiveUpAt = Time.realtimeSinceStartup + 30f;
        }

        void Update()
        {
            // Téléphone (ARCore) : pas d'OpenXR dans l'APK, l'appel lèverait DllNotFoundException à chaque frame.
            if (Evaveo.MRKit.Phone.PhoneMode.Active)
            {
                enabled = false;
                return;
            }
            if (!m_CpuDone)
                m_CpuDone = XrPerformanceSettingsFeature.SetPerformanceLevelHint(PerformanceDomain.Cpu, m_Cpu);
            if (!m_GpuDone)
                m_GpuDone = XrPerformanceSettingsFeature.SetPerformanceLevelHint(PerformanceDomain.Gpu, m_Gpu);
            if (m_CpuDone && m_GpuDone)
            {
                Debug.Log($"[GMPERF] niveaux demandés : CPU {m_Cpu}, GPU {m_Gpu}");
                enabled = false;
            }
            else if (Time.realtimeSinceStartup > m_GiveUpAt)
            {
                Debug.LogWarning("[GMPERF] niveaux de perf refusés (feature OpenXR « XR Performance Settings » inactive ?)");
                enabled = false;
            }
        }
    }
}
