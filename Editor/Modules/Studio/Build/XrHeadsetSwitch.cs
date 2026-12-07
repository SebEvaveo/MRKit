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
                // Mains sur PICO 4 Ultra : rayon et pincement du système par XR_EXT_hand_interaction (doc PICO « Hand
                // tracking » : ajouter Hand Interaction Profile). La règle de validation PICO l'accepte.
                else if (headset == XrHeadset.Pico && f.GetType().Name == "HandInteractionProfile")
                    wanted = true;
                // Validation PICO : « Only the PICO Touch Interaction Profile is supported » (manettes Meta, Microsoft…).
                else if (headset == XrHeadset.Pico && f is OpenXRInteractionFeature && !IsPico(f))
                    wanted = false;
                else if (headset == XrHeadset.Pico && IsPico(f) && k_PicoWanted.Contains(f.GetType().Name))
                    wanted = true;
                if (wanted == f.enabled)
                    continue;
                f.enabled = wanted;
                m_Changed = true;
            }
            if (headset == XrHeadset.Pico)
                ApplyPicoProject();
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
            RestorePicoProject();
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
                   type.Name == "MetaQuestFeature" ||
                   type.Name == "MetaHandTrackingAim";   // XR_FB_hand_tracking_aim : absent du runtime PICO (PicoAimHands le remplace).
        }

        /// <summary>
        /// Réglages du projet PICO (<c>Assets/Resources/PICOProjectSetting.asset</c>) qu'un APK MR du Kit exige : suivi
        /// des mains (permission HAND_TRACKING + méta-donnée, sinon une seule main remonte), mains haute fréquence, et
        /// sécurité MR (pas de limite VR en réalité mixte). Posés le temps du build, remis ensuite.
        /// </summary>
        static readonly (string Field, int Value)[] k_PicoProject =
        {
            ("isHandTracking", 1), ("handTrackingSupportType", 0), ("highFrequencyHand", 1), ("MRSafeguard", 1),
        };

        readonly List<(string Field, int Value)> m_SavedProject = new();
        UnityEngine.Object m_PicoProject;

        void ApplyPicoProject()
        {
            m_PicoProject = AssetDatabase.FindAssets("t:PICOProjectSetting").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadMainAssetAtPath).FirstOrDefault(a => a != null);
            if (m_PicoProject == null) return;
            var so = new SerializedObject(m_PicoProject);
            foreach (var (field, value) in k_PicoProject)
            {
                var prop = so.FindProperty(field);
                if (prop == null) continue;
                var current = prop.propertyType == SerializedPropertyType.Boolean ? (prop.boolValue ? 1 : 0) : prop.intValue;
                m_SavedProject.Add((field, current));
                Set(prop, value);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(m_PicoProject);
        }

        void RestorePicoProject()
        {
            if (m_PicoProject == null || m_SavedProject.Count == 0) return;
            var so = new SerializedObject(m_PicoProject);
            foreach (var (field, value) in m_SavedProject)
                if (so.FindProperty(field) is { } prop) Set(prop, value);
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(m_PicoProject);
        }

        static void Set(SerializedProperty prop, int value)
        {
            if (prop.propertyType == SerializedPropertyType.Boolean) prop.boolValue = value != 0;
            else if (prop.propertyType == SerializedPropertyType.Enum) prop.enumValueIndex = value;
            else prop.intValue = value;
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
