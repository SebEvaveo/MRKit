using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Content.Tests
{
    public class StateTargetTests
    {
        [Test]
        public void Apply_ShowsAndHides_AndUndoesTheOtherValue()
        {
            var root = new GameObject("roof");
            var roof = new GameObject("Toit");
            var inside = new GameObject("Intérieur");
            try
            {
                inside.SetActive(false);
                var target = root.AddComponent<StateTarget>();
                target.SetLooksForTest(new[]
                {
                    new StateTarget.Look { Value = "closed" },
                    new StateTarget.Look { Value = "open", Hide = new[] { roof }, Show = new[] { inside } },
                });
                target.Apply("open");
                Assert.IsFalse(roof.activeSelf);
                Assert.IsTrue(inside.activeSelf);
                target.Apply("closed");
                Assert.IsTrue(roof.activeSelf, "ce que « open » avait caché revient");
                Assert.IsFalse(inside.activeSelf);
                Assert.AreEqual("closed", target.Current);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(roof);
                Object.DestroyImmediate(inside);
            }
        }
    }
}
