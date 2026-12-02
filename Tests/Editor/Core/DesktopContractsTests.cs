using System;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Core.Tests
{
    /// <summary>Le module Desktop pointe et quitte la vue immersive par les interfaces du socle, sans voir les modules.</summary>
    public class DesktopContractsTests
    {
        static Type Find(string fullName, string assembly)
        {
            var type = Type.GetType($"{fullName}, {assembly}");
            Assert.IsNotNull(type, fullName);
            return type;
        }

        [Test]
        public void MRKey_And_PoiPoint_ArePointerTargets()
        {
            Assert.IsTrue(typeof(IPointerTarget).IsAssignableFrom(Find("Evaveo.MRKit.UI.MRKey", "Evaveo.MRKit.UI")));
            Assert.IsTrue(typeof(IPointerTarget).IsAssignableFrom(Find("Evaveo.MRKit.Poi.PoiPoint", "Evaveo.MRKit.Poi")));
        }

        [Test]
        public void MRVideo360Player_IsImmersiveView() =>
            Assert.IsTrue(typeof(IImmersiveView).IsAssignableFrom(Find("Evaveo.MRKit.Video360.MRVideo360Player", "Evaveo.MRKit.Video360.Unity")));
    }
}
