using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace Evaveo.MRKit.Net.Editor
{
    /// <summary>
    /// Adds the permissions Wi-Fi Aware needs to the generated Android manifest.
    /// <para>
    /// Done as a post-process step rather than with <c>Assets/Plugins/Android/AndroidManifest.xml</c>:
    /// that file would <em>replace</em> Unity's manifest instead of merging into it, dropping the
    /// main activity and breaking the build. Same approach as
    /// <c>BoundarylessManifestPostProcessor</c>.
    /// </para>
    /// <para>
    /// <c>neverForLocation</c> is not cosmetic. Without it the framework treats NEARBY_WIFI_DEVICES
    /// as a location permission and <c>publish()</c> throws
    /// <c>SecurityException: Location mode is disabled for the device</c> — which would mean turning
    /// location on by hand on every headset in every school. Verified on a Quest 3: with the flag,
    /// publish succeeds with location off.
    /// </para>
    /// </summary>
    public class WifiAwareManifestPostProcessor : IPostGenerateGradleAndroidProject
    {
        const string k_AndroidNamespace = "http://schemas.android.com/apk/res/android";

        static readonly string[] k_Permissions =
        {
            "android.permission.ACCESS_WIFI_STATE",
            "android.permission.CHANGE_WIFI_STATE",
            "android.permission.CHANGE_NETWORK_STATE",
            "android.permission.ACCESS_NETWORK_STATE",
            "android.permission.NEARBY_WIFI_DEVICES",
            // Local Wi-Fi fallback (LanLink): sockets, and receiving the host's UDP broadcast beacons.
            "android.permission.INTERNET",
            "android.permission.CHANGE_WIFI_MULTICAST_STATE",
        };

        // After the XR packages, like the boundaryless post-processor.
        public int callbackOrder => 101;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning($"Wi-Fi Aware: no Android manifest found at {manifestPath}.");
                return;
            }

            var manifest = new XmlDocument();
            manifest.Load(manifestPath);

            var root = manifest.DocumentElement;
            if (root == null)
                return;

            var changed = false;

            foreach (var permission in k_Permissions)
            {
                if (HasPermission(root, permission))
                    continue;

                var node = manifest.CreateElement("uses-permission");
                node.SetAttribute("name", k_AndroidNamespace, permission);

                if (permission == "android.permission.NEARBY_WIFI_DEVICES")
                    node.SetAttribute("usesPermissionFlags", k_AndroidNamespace, "neverForLocation");

                root.AppendChild(node);
                changed = true;

                Debug.Log($"Wi-Fi Aware: added {permission} to the manifest.");
            }

            if (changed)
                manifest.Save(manifestPath);
        }

        static bool HasPermission(XmlElement root, string permission)
        {
            var nodes = root.SelectNodes("uses-permission");
            if (nodes == null)
                return false;

            foreach (XmlNode node in nodes)
            {
                if (node.Attributes?["name", k_AndroidNamespace]?.Value == permission)
                    return true;
            }

            return false;
        }
    }
}
