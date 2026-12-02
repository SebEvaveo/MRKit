using Evaveo.MRKit.Core;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// The Android side of the local Wi-Fi link: is this headset on a network at all, and the Wi-Fi
    /// multicast lock without which Android drops the host's UDP broadcast beacons before the app sees them.
    /// </summary>
    public static class LocalWifi
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject s_Lock;
#endif

        static float s_CheckedAt = -10f;
        static bool s_OnNetwork;
        static string s_Address = string.Empty;

        /// <summary>
        /// True when an IPv4 address is up on a non-loopback interface (Wi-Fi, a hotspot, Ethernet in the Editor).
        /// Read at most once a second: the panel asks every frame.
        /// </summary>
        public static bool IsOnNetwork(out string address)
        {
            if (Time.unscaledTime - s_CheckedAt >= 1f)
            {
                s_CheckedAt = Time.unscaledTime;
                s_OnNetwork = ReadNetwork(out s_Address);
            }
            address = s_Address;
            return s_OnNetwork;
        }

        static bool ReadNetwork(out string address)
        {
            address = string.Empty;
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;
                    foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork)
                            continue;
                        var text = ua.Address.ToString();
                        if (text.StartsWith("169.254."))
                            continue;   // Link-local: no DHCP answered, not a usable network.
                        address = text;
                        return true;
                    }
                }
            }
            catch (System.Exception e)
            {
                SandboxLog.Warn($"lan: cannot read the network interfaces ({e.Message})");
            }
            return false;
        }

        /// <summary>Holds (or releases) the Wi-Fi multicast lock; no-op off Android.</summary>
        public static void HoldMulticast(bool hold)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (hold && s_Lock == null)
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var wifi = activity.Call<AndroidJavaObject>("getSystemService", "wifi");
                    s_Lock = wifi.Call<AndroidJavaObject>("createMulticastLock", "experis-lan");
                    s_Lock.Call("setReferenceCounted", false);
                    s_Lock.Call("acquire");
                    SandboxLog.Info("lan: Wi-Fi multicast lock held");
                }
                else if (!hold && s_Lock != null)
                {
                    s_Lock.Call("release");
                    s_Lock.Dispose();
                    s_Lock = null;
                    SandboxLog.Info("lan: Wi-Fi multicast lock released");
                }
            }
            catch (System.Exception e)
            {
                SandboxLog.Error($"lan: multicast lock failed ({e.Message}) -- beacons may not be received");
            }
#endif
        }
    }
}
