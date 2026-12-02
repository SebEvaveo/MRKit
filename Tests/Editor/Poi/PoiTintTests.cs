using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Poi.Tests
{
    public sealed class PoiTintTests
    {
        [Test]
        public void KeepsBrightnessAndAlphaOfAuthoredColour()
        {
            // An HDR cyan of the art (max component 1.6) takes the theme's hue at the same brightness.
            var tinted = PoiPoint.Tint(new Color(0.45f, 1.05f, 1.6f, 0.9f), Color.red);
            Assert.AreEqual(1.6f, tinted.r, 1e-4f);
            Assert.AreEqual(0f, tinted.g, 1e-4f);
            Assert.AreEqual(0f, tinted.b, 1e-4f);
            Assert.AreEqual(0.9f, tinted.a, 1e-4f);
        }

        [Test]
        public void WhiteTakesThemeColour()
        {
            var theme = new Color(0.47f, 0.86f, 1f);
            var tinted = PoiPoint.Tint(Color.white, theme);
            Assert.AreEqual(theme.r, tinted.r, 1e-4f);
            Assert.AreEqual(theme.g, tinted.g, 1e-4f);
            Assert.AreEqual(1f, tinted.a, 1e-4f);
        }
    }
}
