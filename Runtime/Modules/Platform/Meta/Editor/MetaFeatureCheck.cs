using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.OpenXR;

namespace Evaveo.MRKit.Platform.Meta.Editor
{
    /// <summary>Features OpenXR dont une XP MR sur Quest a besoin (scan, ancres, occlusion, Guardian, visée des mains).</summary>
    public static class MetaFeatureCheck
    {
        /// <summary>Noms de type des features requises (celles de Meta OpenXR, et la visée des mains de XR Hands).</summary>
        internal static readonly string[] Required =
        {
            "ARSessionFeature", "ARPlaneFeature", "ARBoundingBoxFeature", "ARAnchorFeature", "AROcclusionFeature",
            "BoundaryVisibilityFeature", "MetaHandTrackingAim",
        };

        /// <summary>« cible : feature » absentes ou désactivées pour une cible.</summary>
        public static IReadOnlyList<string> Missing(BuildTargetGroup group)
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (settings == null) return Required.Select(r => $"{group} : {r} (aucun réglage OpenXR)").ToList();
            var features = settings.GetFeatures();
            return Required.Where(r => !features.Any(f => f != null && f.enabled && f.GetType().Name == r && IsMetaOrHands(f.GetType())))
                .Select(r => $"{group} : {r}").ToList();
        }

        // Deux paquets fournissent des features du même nom (Meta OpenXR, Android XR) : seules celles de Meta comptent.
        static bool IsMetaOrHands(System.Type type) =>
            (type.Namespace ?? "").Contains("Meta") || (type.Namespace ?? "").Contains("Hands");

        /// <summary>
        /// Features manquantes pour Android, la cible du casque. Standalone (Editor, PC) n'a aujourd'hui aucune feature
        /// Meta activée dans ce projet : il est rapporté par le menu, pas compté ici.
        /// </summary>
        public static IReadOnlyList<string> Missing() => Missing(BuildTargetGroup.Android);

        [MenuItem("MRKit/Platform/Meta features")]
        static void Report()
        {
            var android = Missing(BuildTargetGroup.Android);
            var standalone = Missing(BuildTargetGroup.Standalone);
            Debug.Log("[Platform.Meta] Android : " + (android.Count == 0 ? "OK" : string.Join(", ", android)) +
                      "\n[Platform.Meta] Standalone (Editor, PC) : " + (standalone.Count == 0 ? "OK" : string.Join(", ", standalone)));
        }
    }
}
