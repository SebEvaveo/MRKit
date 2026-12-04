using System;
using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Coche les features OpenXR Android du casque visé par la fiche le temps d'un build, puis remet l'état d'avant
    /// (<see cref="Dispose"/>). Un APK n'embarque qu'un chargeur OpenXR : « Meta Quest Support » et « PICO Support »
    /// ne peuvent pas être actives ensemble. Quest : features PICO décochées. PICO : features Meta décochées, celles
    /// du SDK PICO dont le Kit a besoin cochées (session et caméra AR Foundation, passthrough, Scene Capture, ancres,
    /// manettes PICO 4 / 4 Ultra).
    /// </summary>
    public sealed class XrHeadsetSwitch : IDisposable
    {
        const string k_PicoAssembly = "Unity.XR.OpenXR.Features.PICOSupport";

        /// <summary>Features PICO cochées pour un APK PICO ; les deux premières sont obligatoires.</summary>
        static readonly string[] k_PicoNeeded = { "PICOFeature", "PICOSceneCapture" };
        static readonly string[] k_PicoWanted =
        {
            "PICOFeature", "PICOSceneCapture", "OpenXRExtensions", "PassthroughFeature", "PICOSpatialAnchor",
            "PICO4ControllerProfile", "PICO4UltraControllerProfile",
        };

        readonly List<(OpenXRFeature Feature, bool Enabled)> m_Saved = new();
        readonly OpenXRSettings m_Settings;
        readonly bool m_Changed;

        XrHeadsetSwitch(OpenXRSettings settings, XrHeadset headset)
        {
            m_Settings = settings;
            foreach (var f in settings.GetFeatures())
                m_Saved.Add((f, f.enabled));

            foreach (var f in settings.GetFeatures())
            {
                var wanted = f.enabled;
                if (headset == XrHeadset.Quest && IsPico(f))
                    wanted = false;
                else if (headset == XrHeadset.Pico && IsMeta(f))
                    wanted = false;
                // Validation PICO : « Only the PICO Touch Interaction Profile is supported » (mains, regard, manettes Meta…).
                else if (headset == XrHeadset.Pico && f is OpenXRInteractionFeature && !IsPico(f))
                    wanted = false;
                else if (headset == XrHeadset.Pico && IsPico(f) && k_PicoWanted.Contains(f.GetType().Name))
                    wanted = true;
                if (wanted == f.enabled)
                    continue;
                f.enabled = wanted;
                m_Changed = true;
            }
            // Rien n'a basculé (build Quest sans SDK PICO) : le fichier de réglages n'est pas réécrit.
            if (m_Changed)
                EditorUtility.SetDirty(settings);
        }

        /// <summary>
        /// Bascule vers <paramref name="headset"/> ; null et <paramref name="error"/> si c'est impossible (réglages
        /// OpenXR absents, SDK PICO non installé).
        /// </summary>
        public static XrHeadsetSwitch Apply(XrHeadset headset, out string error)
        {
            error = null;
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings == null)
            {
                error = "réglages OpenXR Android absents";
                return null;
            }
            if (headset == XrHeadset.Pico)
            {
                var missing = k_PicoNeeded.Where(n => !settings.GetFeatures().Any(f => IsPico(f) && f.GetType().Name == n)).ToArray();
                if (missing.Length > 0)
                {
                    error = $"SDK PICO OpenXR absent ou incomplet ({string.Join(", ", missing)}) : installer le paquet com.unity.xr.openxr.picoxr";
                    return null;
                }
            }
            return new XrHeadsetSwitch(settings, headset);
        }

        public void Dispose()
        {
            if (!m_Changed)
                return;
            foreach (var (feature, enabled) in m_Saved)
                if (feature != null)
                    feature.enabled = enabled;
            if (m_Settings != null)
            {
                EditorUtility.SetDirty(m_Settings);
                AssetDatabase.SaveAssetIfDirty(m_Settings);
            }
        }

        /// <summary>Features du SDK PICO : son assembly principale et celle de ses profils de manettes (<c>Unity.XR.OpenXRPico</c>).</summary>
        static bool IsPico(OpenXRFeature f)
        {
            var assembly = f.GetType().Assembly.GetName().Name;
            return assembly == k_PicoAssembly || assembly == "Unity.XR.OpenXRPico";
        }

        /// <summary>Features du paquet Meta OpenXR, plus « Meta Quest Support » (dans le paquet OpenXR d'Unity).</summary>
        static bool IsMeta(OpenXRFeature f)
        {
            var type = f.GetType();
            return type.Assembly.GetName().Name.StartsWith("Unity.XR.MetaOpenXR", StringComparison.Ordinal) ||
                   type.Name == "MetaQuestFeature";
        }

        /// <summary>Le casque dont les features sont actives pour Android : PICO si « PICO Support » l'est.</summary>
        public static XrHeadset ActiveAndroidHeadset()
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            return settings != null && settings.GetFeatures().Any(f => f.enabled && IsPico(f) && f.GetType().Name == "PICOFeature")
                ? XrHeadset.Pico
                : XrHeadset.Quest;
        }
    }
}
