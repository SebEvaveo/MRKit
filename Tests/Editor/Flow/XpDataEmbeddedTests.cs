using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Evaveo.MRKit.Flow.Tests
{
    public class XpDataEmbeddedTests
    {
        static XpDataEntry Entry(string id, int version, string published = "2026-12-23 10:00") => new() { id = id, version = version, published = published };

        static XpDataManifest Manifest(params XpDataEntry[] xps) => new() { xps = xps.ToList() };

        [Test]
        public void Merge_KeepsTheManifest_WithoutEmbeddedXps()
        {
            Assert.IsNull(XpDataEmbedded.Merge(null, new List<XpDataEntry>(), _ => true));
            var manifest = Manifest(Entry("A", 1));
            Assert.AreSame(manifest, XpDataEmbedded.Merge(manifest, null, _ => true));
        }

        [Test]
        public void Merge_ShowsEmbeddedXps_OnAFreshHeadsetOffline() =>
            CollectionAssert.AreEqual(new[] { "A" }, XpDataEmbedded.Merge(null, new[] { Entry("A", 3) }, _ => true).xps.Select(x => x.id));

        [TestCase(4, "2026-12-23 10:00", 4, TestName = "newer on the server wins")]
        [TestCase(2, "2026-12-23 10:00", 3, TestName = "older on the server loses")]
        public void Merge_PicksTheNewest(int serverVersion, string published, int expected) =>
            Assert.AreEqual(expected, XpDataEmbedded.Merge(Manifest(Entry("A", serverVersion, published)), new[] { Entry("A", 3) }, _ => true).xps.Single().version);

        [Test]
        public void Merge_SameVersionRepublishedLater_KeepsTheServer()
        {
            var server = Entry("A", 3, "2026-12-24 09:00");
            Assert.AreSame(server, XpDataEmbedded.Merge(Manifest(server), new[] { Entry("A", 3) }, _ => true).xps.Single());
        }

        [Test]
        public void Merge_ServerNeedsANewerHub_KeepsTheEmbeddedOne() =>
            Assert.AreEqual(3, XpDataEmbedded.Merge(Manifest(Entry("A", 9)), new[] { Entry("A", 3) }, e => e.version < 9).xps.Single().version);

        [Test]
        public void LocalPath_RedirectsOnlyEmbeddedFiles()
        {
            var files = new HashSet<string> { "A/a_1.bundle" };
            Assert.AreEqual("local/A/a_1.bundle", XpDataEmbedded.LocalPath("http://s/Android/A/a_1.bundle", "http://s/Android/", files, "local/"));
            Assert.AreEqual("http://s/Android/A/a_2.bundle", XpDataEmbedded.LocalPath("http://s/Android/A/a_2.bundle", "http://s/Android/", files, "local/"));
            Assert.AreEqual("Assets/x.prefab", XpDataEmbedded.LocalPath("Assets/x.prefab", "http://s/Android/", files, "local/"));
        }
    }
}
