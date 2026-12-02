using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Evaveo.MRKit.UI.Editor
{
    /// <summary>
    /// The Kit's TextMeshPro font (Inter-Regular SDF, the 3D keys' labels) has a static atlas of basic Latin only: Greek,
    /// Maltese (ħ ġ ż ċ) and Arabic showed as boxes. This adds two dynamic fallbacks built from the fonts already in
    /// Packages/com.evaveo.mrkit/Runtime/Core/Fonts — Inter (full Latin and Greek) and Noto Sans Arabic (with the presentation forms the
    /// <c>ArabicShaper</c> produces) — and lists them as fallbacks of Inter-Regular SDF. Safe to run again.
    /// </summary>
    public static class TmpFontFallbacks
    {
        const string k_Dir = "Packages/com.evaveo.mrkit/Runtime/Core/Fonts";
        const string k_Main = k_Dir + "/Inter-Regular SDF.asset";

        static readonly (string ttf, string asset)[] k_Fallbacks =
        {
            ("Inter-Regular.ttf", "Inter-Regular Dynamic SDF.asset"),
            ("NotoSansArabic-Regular.ttf", "NotoSansArabic TMP SDF.asset"),
        };

        [MenuItem("MRKit/Langues/Polices TextMeshPro (grec, maltais, arabe)")]
        static void Menu() => Debug.Log(Run());

        public static string Run()
        {
            var main = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(k_Main);
            if (main == null)
                return "ERREUR police introuvable : " + k_Main;
            main.fallbackFontAssetTable ??= new List<TMP_FontAsset>();
            var made = new List<string>();
            foreach (var (ttf, assetName) in k_Fallbacks)
            {
                var path = $"{k_Dir}/{assetName}";
                var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if (asset == null)
                {
                    var font = AssetDatabase.LoadAssetAtPath<Font>($"{k_Dir}/{ttf}");
                    if (font == null)
                        return "ERREUR police source introuvable : " + ttf;
                    asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024,
                        AtlasPopulationMode.Dynamic, true);
                    asset.name = System.IO.Path.GetFileNameWithoutExtension(assetName);
                    AssetDatabase.CreateAsset(asset, path);
                    // The atlas and its material live inside the font asset.
                    foreach (var tex in asset.atlasTextures)
                    {
                        tex.name = asset.name + " Atlas";
                        AssetDatabase.AddObjectToAsset(tex, asset);
                    }
                    asset.material.name = asset.name + " Material";
                    AssetDatabase.AddObjectToAsset(asset.material, asset);
                    made.Add(asset.name);
                }
                if (!main.fallbackFontAssetTable.Contains(asset))
                    main.fallbackFontAssetTable.Add(asset);
                // Also global (TMP Settings): texts in another TMP font (LiberationSans, the TMP default) get them too.
                var global = TMP_Settings.fallbackFontAssets;
                if (global != null && !global.Contains(asset))
                    global.Add(asset);
            }
            if (TMP_Settings.instance != null)
                EditorUtility.SetDirty(TMP_Settings.instance);
            EditorUtility.SetDirty(main);
            AssetDatabase.SaveAssets();
            return $"OK polices de repli de {main.name} : {string.Join(", ", main.fallbackFontAssetTable.ConvertAll(f => f != null ? f.name : "null"))}" +
                   (made.Count > 0 ? $" (créées : {string.Join(", ", made)})" : "");
        }
    }
}
