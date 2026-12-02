using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.UI.Tests
{
    public class MRTooltipTests
    {
        [Test]
        public void Label_UsesTheThemeClassAndAdvancedText()
        {
            var label = MRTooltip.CreateLabel();
            Assert.IsTrue(label.ClassListContains(MRTooltip.UssClass));
            Assert.AreEqual(TextGeneratorType.Advanced, label.style.unityTextGenerator.value);
        }

        [Test]
        public void Show_WithoutPanel_DoesNothing()
        {
            MRTooltip.Configure(null);
            var owner = new GameObject("owner");
            try
            {
                MRTooltip.Show(owner, "x", Vector3.zero, Quaternion.identity);
                Assert.IsNull(Object.FindAnyObjectByType<MRTooltip>());
                MRTooltip.Hide(owner);   // No tooltip: nothing to hide, no error.
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }
    }
}
