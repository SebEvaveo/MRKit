using System.IO;
using Evaveo.MRKit.Lighting.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Lighting.Tests
{
    /// <summary>
    /// The Android import of a board's lightmaps (size, compression), on temporary textures named like a bake's output.
    /// A rebake writes new files, so this setting must come from the fiche every time, never be put by hand once.
    /// </summary>
    public sealed class LightmapAndroidTests
    {
        const string k_Folder = "Assets/__MRKitTestTemp/TempLightmaps";
        const string k_Prefab = "Assets/Somewhere/PF_Board.prefab";

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(k_Folder))
                { if (!AssetDatabase.IsValidFolder("Assets/__MRKitTestTemp")) AssetDatabase.CreateFolder("Assets", "__MRKitTestTemp"); AssetDatabase.CreateFolder("Assets/__MRKitTestTemp", "TempLightmaps"); }
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(k_Folder);

        static string MakeTexture(string name)
        {
            var path = $"{k_Folder}/{name}.png";
            var tex = new Texture2D(64, 64);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            return path;
        }

        static TextureImporterPlatformSettings Android(string path) =>
            ((TextureImporter)AssetImporter.GetAtPath(path)).GetPlatformTextureSettings("Android");

        [Test]
        public void ApplyAndroid_SetsSizeAndCompression_OnTheBoardsLightmapsOnly()
        {
            var light = MakeTexture("PF_Board_Lightmap-0_light");
            var other = MakeTexture("T_Unrelated");

            var result = PrefabLightmapBaker.ApplyAndroid(k_Prefab, k_Folder, 1024, TextureImporterFormat.ASTC_6x6);
            StringAssert.StartsWith("OK 1 lightmaps réglées", result);
            var a = Android(light);
            Assert.IsTrue(a.overridden);
            Assert.AreEqual(1024, a.maxTextureSize);
            Assert.AreEqual(TextureImporterFormat.ASTC_6x6, a.format);
            Assert.IsFalse(Android(other).overridden, "only the board's lightmaps");

            StringAssert.StartsWith("OK 0 lightmaps réglées (1 déjà bonnes)",
                PrefabLightmapBaker.ApplyAndroid(k_Prefab, k_Folder, 1024, TextureImporterFormat.ASTC_6x6));
            var state = PrefabLightmapBaker.AndroidState(k_Prefab, k_Folder);
            Assert.AreEqual(1, state.Count);
            Assert.AreEqual(1024, state[0].maxSize);
        }

        [Test]
        public void ApplyAndroid_NoLightmaps_SaysToBakeFirst()
        {
            StringAssert.StartsWith("ERREUR aucune lightmap",
                PrefabLightmapBaker.ApplyAndroid(k_Prefab, k_Folder, 1024, TextureImporterFormat.ASTC_6x6));
        }
    }
}
