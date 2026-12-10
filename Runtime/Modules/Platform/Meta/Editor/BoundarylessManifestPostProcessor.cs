using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace Evaveo.MRKit.Platform.Meta.Editor
{
    /// <summary>
    /// Adds Meta's "Boundaryless Mode" feature flag to the generated Android manifest, so the
    /// Guardian boundary is disabled while this MR app runs (standalone/native only).
    /// <para>
    /// This is done as a post-process step rather than with a custom
    /// <c>Assets/Plugins/Android/AndroidManifest.xml</c>: that file would *replace* Unity's default
    /// manifest instead of merging into it, dropping the main activity declaration and breaking the
    /// manifest merger. The Meta OpenXR package injects its own entries the same way.
    /// </para>
    /// </summary>
    public class BoundarylessManifestPostProcessor : IPostGenerateGradleAndroidProject
    {
        const string k_BoundarylessFeature = "com.oculus.feature.BOUNDARYLESS_APP";
        const string k_AndroidNamespace = "http://schemas.android.com/apk/res/android";

        // Run after the XR packages have made their own manifest changes.
        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            // APK téléphone (XpBuild.BuildPhone) : rien de Quest, le Play Store et le téléphone refuseraient la feature.
            if (UnityEditor.SessionState.GetBool("MRKit.BuildingPhone", false))
                return;
            // APK d'un autre casque (fiche PICO : « Meta Quest Support » décochée le temps du build) : rien de Meta.
            var openXr = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(UnityEditor.BuildTargetGroup.Android);
            if (openXr != null && !System.Linq.Enumerable.Any(openXr.GetFeatures(), f => f.enabled && f.GetType().Name == "MetaQuestFeature"))
                return;

            var manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning($"Boundaryless Mode: no Android manifest found at {manifestPath}.");
                return;
            }

            var manifest = new XmlDocument();
            manifest.Load(manifestPath);

            var root = manifest.DocumentElement;
            if (root == null)
                return;

            foreach (XmlNode node in root.SelectNodes("uses-feature"))
            {
                if (node.Attributes?["name", k_AndroidNamespace]?.Value == k_BoundarylessFeature)
                    return; // Already present.
            }

            var usesFeature = manifest.CreateElement("uses-feature");
            usesFeature.SetAttribute("name", k_AndroidNamespace, k_BoundarylessFeature);
            usesFeature.SetAttribute("required", k_AndroidNamespace, "true");
            root.AppendChild(usesFeature);

            manifest.Save(manifestPath);
        }
    }
}
