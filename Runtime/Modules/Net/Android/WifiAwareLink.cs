using Evaveo.MRKit.Core;
using Evaveo.MRKit.Permissions;
using System;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Evaveo.MRKit.Net
{
    /// <summary>Mirrors the <c>STATE_*</c> constants of <c>AwareLink.java</c>, ordinal for ordinal.</summary>
    public enum AwareState
    {
        Idle = 0,
        Unsupported = 1,
        Attaching = 2,
        Advertising = 3,
        Searching = 4,
        PeerFound = 5,
        Connected = 6,
        Failed = 7,
    }

    /// <summary>
    /// C# side of the Wi-Fi Aware link: talks to the <c>com.evaveo.awarelink.AwareLink</c> Java
    /// plugin and pumps its log into <see cref="SandboxLog"/>.
    /// <para>
    /// Polling rather than callbacks: the Java side keeps its own threads, and Unity reads a
    /// snapshot on the main thread. No UnitySendMessage, no marshalling of callbacks, nothing that
    /// can fire while the scene is being torn down.
    /// </para>
    /// <para>
    /// In the Editor there is no Android runtime, so every call is a no-op that says so out loud
    /// instead of throwing — the sandbox scene still opens and the rest of the panel stays usable.
    /// </para>
    /// </summary>
    public class WifiAwareLink : MonoBehaviour
    {
        const string k_JavaClass = "com.evaveo.awarelink.AwareLink";
        const string k_NearbyWifiPermission = "android.permission.NEARBY_WIFI_DEVICES";
        const float k_PollInterval = 0.25f;

        /// <summary>Service name both sides must agree on; arbitrary, but it has to match.</summary>
        public const string k_ServiceName = "godmode";

        AndroidJavaObject m_Link;
        float m_NextPoll;

        public AwareState State { get; private set; } = AwareState.Idle;

        public string PeerAddress { get; private set; } = string.Empty;

        public bool IsAvailable { get; private set; }

        /// <summary>True once the plugin has been reached, whether or not the radio supports Aware.</summary>
        public bool IsInitialised => m_Link != null;

        void Awake()
        {
            RequestPermissionThenInitialise();
        }

        /// <summary>
        /// NEARBY_WIFI_DEVICES is a runtime permission: having it in the manifest is not enough, and
        /// without it <c>publish()</c> throws. Asking here means nobody has to run
        /// <c>adb shell pm grant</c> on every headset before a session.
        /// </summary>
        void RequestPermissionThenInitialise()
        {
            // Through the queue: the room asks for USE_SCENE at the same moment, and Android drops a
            // request made while another dialog is up -- on a fresh headset this one was never shown.
            PermissionDenied = false;
            PermissionQueue.Request(k_NearbyWifiPermission, () =>
            {
                SandboxLog.Ok("NEARBY_WIFI_DEVICES granted");
                PermissionDenied = false;
                if (m_Link == null)
                    Initialise();
            }, dontAskAgain =>
            {
                SandboxLog.Error(dontAskAgain
                    ? "NEARBY_WIFI_DEVICES denied for good -- grant 'Nearby devices' in Settings > Apps > Permissions"
                    : "NEARBY_WIFI_DEVICES denied -- the Aware link cannot start");
                PermissionDenied = true;
                PermissionDeniedForGood = dontAskAgain;
                IsAvailable = false;
            });
        }

        /// <summary>The user refused NEARBY_WIFI_DEVICES: there is no link until it is granted.</summary>
        public bool PermissionDenied { get; private set; }

        /// <summary>Refused with "don't ask again": only the system settings can grant it now.</summary>
        public bool PermissionDeniedForGood { get; private set; }

        /// <summary>Asks for NEARBY_WIFI_DEVICES again (after a refusal), then starts the plugin.</summary>
        public void RetryPermission()
        {
            if (m_Link == null)
                RequestPermissionThenInitialise();
        }

        void OnDestroy()
        {
            Stop();
            m_Link?.Dispose();
            m_Link = null;
        }

        void Update()
        {
            if (m_Link == null || Time.unscaledTime < m_NextPoll)
                return;

            m_NextPoll = Time.unscaledTime + k_PollInterval;
            Poll();
        }

        void Initialise()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");

                m_Link = new AndroidJavaObject(k_JavaClass);
                IsAvailable = m_Link.Call<bool>("init", activity);

                SandboxLog.Ok($"Wi-Fi Aware plugin loaded, radio supported = {IsAvailable}");
                DrainJavaLog();
            }
            catch (Exception e)
            {
                SandboxLog.Error($"could not load the Wi-Fi Aware plugin: {e.Message}");
                m_Link = null;
                IsAvailable = false;
            }
#else
            SandboxLog.Warn("Wi-Fi Aware is Android only; running in the Editor, the link is disabled");
            IsAvailable = false;
#endif
        }

        public void StartHost()
        {
            if (!Guard("StartHost"))
                return;

            SandboxLog.Info($"starting as HOST on service '{k_ServiceName}'");
            m_Link.Call("startHost", k_ServiceName);
        }

        public void StartClient()
        {
            if (!Guard("StartClient"))
                return;

            SandboxLog.Info($"starting as CLIENT on service '{k_ServiceName}'");
            m_Link.Call("startClient", k_ServiceName);
        }

        public void Stop()
        {
            if (m_Link == null)
                return;

            SandboxLog.Info("stopping the Aware link");
            m_Link.Call("stop");
            DrainJavaLog();
        }

        /// <summary>Host: to every connected client. Client: to the host. Queued on the Java writer thread.</summary>
        public void SendLine(string line)
        {
            if (m_Link == null || !IsAvailable)
                return;

            try
            {
                m_Link.Call("sendLine", line);
            }
            catch (Exception e)
            {
                SandboxLog.Error($"sendLine failed: {e.Message}");
            }
        }

        /// <summary>Lines received since the last call, as "peer\tline" entries. Empty when nothing arrived.</summary>
        public string PollLines()
        {
            if (m_Link == null || !IsAvailable)
                return string.Empty;

            try
            {
                return m_Link.Call<string>("pollLines");
            }
            catch (Exception e)
            {
                SandboxLog.Error($"pollLines failed: {e.Message}");
                return string.Empty;
            }
        }

        /// <summary>Connected peer numbers, as "1,2,4". Client side: "0" once the host socket is up.</summary>
        public string Peers()
        {
            if (m_Link == null || !IsAvailable)
                return string.Empty;

            try
            {
                return m_Link.Call<string>("getPeers");
            }
            catch (Exception e)
            {
                SandboxLog.Error($"getPeers failed: {e.Message}");
                return string.Empty;
            }
        }

        bool Guard(string what)
        {
            if (m_Link == null)
            {
                SandboxLog.Error($"{what}: plugin not loaded (Editor, or the .jar is missing from the build)");
                return false;
            }

            if (!IsAvailable)
            {
                SandboxLog.Error($"{what}: this headset has no Wi-Fi Aware radio -- Quest 3 only, not Quest 3S");
                return false;
            }

            return true;
        }

        void Poll()
        {
            try
            {
                var state = (AwareState)m_Link.Call<int>("getState");
                if (state != State)
                {
                    SandboxLog.Info($"state {State} -> {state}");
                    State = state;
                }

                var peer = m_Link.Call<string>("getPeerAddress");
                if (!string.IsNullOrEmpty(peer) && peer != PeerAddress)
                {
                    PeerAddress = peer;
                    SandboxLog.Ok($"peer address {peer}");
                }

                DrainJavaLog();
            }
            catch (Exception e)
            {
                SandboxLog.Error($"poll failed: {e.Message}");
            }
        }

        void DrainJavaLog()
        {
            var dump = m_Link.Call<string>("drainLog");
            if (string.IsNullOrEmpty(dump))
                return;

            foreach (var line in dump.Split('\n'))
            {
                if (!string.IsNullOrWhiteSpace(line))
                    SandboxLog.Info($"[java] {line}");
            }
        }
    }
}
