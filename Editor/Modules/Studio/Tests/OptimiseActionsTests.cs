using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Tests
{
    /// <summary>Apply / Revert on temporary assets; the real journal is saved before and restored after.</summary>
    public sealed class OptimiseActionsTests
    {
        const string k_Folder = "Assets/__MRKitTestTemp/TempOptimise";
        string m_Journal;

        [SetUp]
        public void SetUp()
        {
            m_Journal = File.Exists(OptimisationJournal.Path) ? File.ReadAllText(OptimisationJournal.Path) : null;
            if (!AssetDatabase.IsValidFolder(k_Folder))
                { if (!AssetDatabase.IsValidFolder("Assets/__MRKitTestTemp")) AssetDatabase.CreateFolder("Assets", "__MRKitTestTemp"); AssetDatabase.CreateFolder("Assets/__MRKitTestTemp", "TempOptimise"); }
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(k_Folder);
            if (m_Journal != null)
                File.WriteAllText(OptimisationJournal.Path, m_Journal);
            else if (File.Exists(OptimisationJournal.Path))
                File.Delete(OptimisationJournal.Path);
        }

        static string MakeTexture(int size)
        {
            var path = $"{k_Folder}/T_{size}.png";
            var tex = new Texture2D(size, size);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
            return path;
        }

        static int AndroidMax(string path)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var a = ti.GetPlatformTextureSettings("Android");
            return a.overridden ? a.maxTextureSize : ti.maxTextureSize;
        }

        [Test]
        public void CapTextureWritesAndroidOverrideAndReverts()
        {
            var big = MakeTexture(1024);
            var small = MakeTexture(128);
            var result = OptimiseActions.CapTexturesAndroid("TestXp", k_Folder, 256);
            StringAssert.StartsWith("OK 2 textures", result, "the import cap counts, not the source size");
            Assert.AreEqual(256, AndroidMax(big));

            var id = OptimisationJournal.Load().Entries[^1].Id;
            StringAssert.StartsWith("OK", OptimiseActions.Revert(id));
            Assert.AreEqual(2048, AndroidMax(big));
            Assert.AreEqual(2048, AndroidMax(small));
        }

        [Test]
        public void RevertRefusedAfterManualChange()
        {
            var big = MakeTexture(1024);
            OptimiseActions.CapTexturesAndroid("TestXp", k_Folder, 256);
            var id = OptimisationJournal.Load().Entries[^1].Id;

            var ti = (TextureImporter)AssetImporter.GetAtPath(big);
            var a = ti.GetPlatformTextureSettings("Android");
            a.maxTextureSize = 512;   // Someone changed it by hand since.
            ti.SetPlatformTextureSettings(a);
            ti.SaveAndReimport();

            StringAssert.StartsWith("ERREUR", OptimiseActions.Revert(id));
            Assert.AreEqual(512, AndroidMax(big), "the hand-made value is kept");
        }

        [Test]
        public void HideAndRevertRestoresEnabled()
        {
            var go = new GameObject("Board");
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Box";
            cube.transform.SetParent(go.transform);
            var path = $"{k_Folder}/Board.prefab";
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);

            StringAssert.StartsWith("OK 1", OptimiseActions.HideRenderers("TestXp", path, new[] { "Box" }));
            Assert.IsFalse(AssetDatabase.LoadAssetAtPath<GameObject>(path).transform.Find("Box").GetComponent<Renderer>().enabled);
            var id = OptimisationJournal.Load().Entries[^1].Id;
            StringAssert.StartsWith("OK", OptimiseActions.Revert(id));
            Assert.IsTrue(AssetDatabase.LoadAssetAtPath<GameObject>(path).transform.Find("Box").GetComponent<Renderer>().enabled);
        }
    }
}
