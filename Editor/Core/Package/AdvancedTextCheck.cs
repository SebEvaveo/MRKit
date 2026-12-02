using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Les panneaux du Kit (UI Toolkit) utilisent le générateur de texte avancé (arabe, polices de repli). Sans lui,
    /// chaque panneau logue une erreur en Play. Le réglage du projet hôte est interne à Unity : ce contrôle prévient au
    /// chargement de l'Editor et le menu <c>MRKit/Activer le texte avancé (UI Toolkit)</c> l'active.
    /// </summary>
    [InitializeOnLoad]
    static class AdvancedTextCheck
    {
        const string k_Menu = "MRKit/Activer le texte avancé (UI Toolkit)";

        static AdvancedTextCheck() => EditorApplication.delayCall += () =>
        {
            if (IsEnabled() == false)
                Debug.LogWarning("MRKit : le générateur de texte avancé de UI Toolkit est désactivé (Project Settings → UI Toolkit). " +
                                 "Les panneaux du Kit en ont besoin : menu « " + k_Menu + " ».");
        };

        static PropertyInfo Property() =>
            System.Type.GetType("UnityEditor.UIElements.UIToolkitProjectSettings, UnityEditor.UIElementsModule")
                ?.GetProperty("enableAdvancedText", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        /// <summary>null quand la version de Unity n'expose plus ce réglage.</summary>
        internal static bool? IsEnabled() => Property()?.GetValue(null) as bool?;

        [MenuItem(k_Menu)]
        static void Enable()
        {
            var property = Property();
            if (property == null || !property.CanWrite)
            {
                Debug.LogError("MRKit : réglage introuvable dans cette version de Unity ; l'activer dans Project Settings → UI Toolkit.");
                return;
            }
            property.SetValue(null, true);
            Debug.Log("MRKit : générateur de texte avancé activé.");
        }

        [MenuItem(k_Menu, true)]
        static bool CanEnable() => IsEnabled() == false;
    }
}
