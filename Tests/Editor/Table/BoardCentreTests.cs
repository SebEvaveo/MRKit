using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Table.Tests
{
    public class BoardCentreTests
    {
        [Test]
        public void HiddenObjectsDoNotMoveTheCentre()
        {
            var root = new GameObject("maquette");
            try
            {
                Box(root, Vector3.zero);
                Box(root, new Vector3(0f, 0f, 3f)).SetActive(false);
                Assert.AreEqual(0f, TablePlacement.MeasureCentre(root.transform).magnitude, 1e-4f);
                Box(root, new Vector3(2f, 0f, 0f));
                Assert.AreEqual(1f, TablePlacement.MeasureCentre(root.transform).x, 1e-4f, "le visible compte");
            }
            finally { Object.DestroyImmediate(root); }
        }

        static GameObject Box(GameObject root, Vector3 at)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at;
            return go;
        }
    }
}
