using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Tests
{
    [XpEditorExtension("TestXpExtension")]
    sealed class TestXpExtension : IXpEditorExtension
    {
        public string BakePrefab => "Assets/Test.prefab";
        public string BakeOutFolder => null;
        public bool MayBake(Renderer r) => true;
        public bool MayTouch(Renderer r) => r.name != "keep";
        public void PrepareBake(GameObject instance) { }
    }

    public sealed class XpExtensionsTests
    {
        [Test]
        public void ForUnknownXpReturnsNull() => Assert.IsNull(XpEditorExtensions.For("NoSuchXp"));

        [Test]
        public void ForFindsDecoratedClass()
        {
            var ext = XpEditorExtensions.For("TestXpExtension");
            Assert.IsNotNull(ext);
            Assert.AreEqual("Assets/Test.prefab", ext.BakePrefab);
        }

        [Test]
        public void MayTouchCombinesKitAndXpRules()
        {
            var ext = XpEditorExtensions.For("TestXpExtension");
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var r = go.GetComponent<Renderer>();
                Assert.IsTrue(XpEditorExtensions.MayTouch(ext, r));
                go.name = "keep";
                Assert.IsFalse(XpEditorExtensions.MayTouch(ext, r), "the XP says no");
                go.name = "cube";
                go.AddComponent<Animator>();
                Assert.IsFalse(XpEditorExtensions.MayTouch(ext, r), "under an Animator: it moves");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
