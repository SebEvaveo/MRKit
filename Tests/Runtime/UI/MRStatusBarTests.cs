using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Evaveo.MRKit.UI.Tests
{
    public class MRStatusBarTests
    {
        [UnityTest]
        public IEnumerator StatusBar_IsHidden_UntilAModelShowsSomething()
        {
            var go = new GameObject("StatusBar");
            go.AddComponent<MRStatusBar>();
            yield return null;
            Assert.IsFalse(go.activeSelf, "une barre posée dans la scène reste cachée tant que le démarrage ne l'a pas remplie");
            Object.Destroy(go);
        }
    }
}
