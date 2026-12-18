using System.Collections.Generic;
using Evaveo.MRKit.Lighting;
using UnityEditor;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>
    /// Noms des calques de lumière du Kit dans les réglages du projet (Tags and Layers → Rendering Layers) :
    /// « Light Layer 01 » à « Light Layer 10 » aux indices fixes de <see cref="LightLayers"/>. N'écrase jamais un nom
    /// donné à ces indices par autre chose : le signale. Retourne « OK … » / « ERREUR … ».
    /// </summary>
    public static class LightLayerNames
    {
        const string k_TagManager = "ProjectSettings/TagManager.asset";

        /// <summary>Calques de la plage dont le nom n'est pas encore le bon (vide = tout est en place).</summary>
        public static List<string> Missing()
        {
            var missing = new List<string>();
            var layers = Layers(out _);
            for (int slot = 1; slot <= LightLayers.Count; slot++)
            {
                int i = LightLayers.Index(slot);
                var name = layers != null && i < layers.arraySize ? layers.GetArrayElementAtIndex(i).stringValue : "";
                if (name != LightLayers.Name(slot))
                    missing.Add(LightLayers.Name(slot));
            }
            return missing;
        }

        /// <summary>Nomme les calques de la plage ; refuse si un indice porte déjà un autre nom.</summary>
        public static string Ensure()
        {
            var layers = Layers(out var so);
            if (layers == null)
                return "ERREUR Rendering Layers introuvables dans " + k_TagManager;
            int last = LightLayers.Index(LightLayers.Count);
            for (int slot = 1; slot <= LightLayers.Count; slot++)
            {
                int i = LightLayers.Index(slot);
                if (i >= layers.arraySize)
                    continue;
                var name = layers.GetArrayElementAtIndex(i).stringValue;
                if (!string.IsNullOrEmpty(name) && name != LightLayers.Name(slot))
                    return $"ERREUR Rendering Layer {i} déjà nommé « {name} » : rien changé (libérer l'indice ou déplacer la plage du Kit)";
            }
            int renamed = 0;
            while (layers.arraySize <= last)
                layers.InsertArrayElementAtIndex(layers.arraySize);
            for (int slot = 1; slot <= LightLayers.Count; slot++)
            {
                var p = layers.GetArrayElementAtIndex(LightLayers.Index(slot));
                if (p.stringValue == LightLayers.Name(slot))
                    continue;
                p.stringValue = LightLayers.Name(slot);
                renamed++;
            }
            if (renamed == 0)
                return "OK calques de lumière déjà nommés";
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return $"OK {renamed} calque(s) de lumière nommé(s) (Rendering Layers {LightLayers.FirstIndex} à {last})";
        }

        static SerializedProperty Layers(out SerializedObject so)
        {
            so = null;
            var assets = AssetDatabase.LoadAllAssetsAtPath(k_TagManager);
            if (assets == null || assets.Length == 0)
                return null;
            so = new SerializedObject(assets[0]);
            return so.FindProperty("m_RenderingLayers");
        }
    }
}
