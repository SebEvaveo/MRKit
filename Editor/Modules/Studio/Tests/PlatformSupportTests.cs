using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Tests
{
    public class PlatformSupportTests
    {
        [Test]
        public void Headset_ProvidesEverythingAModuleCanAsk()
        {
            foreach (var c in System.Enum.GetValues(typeof(Capability)).Cast<Capability>())
                Assert.AreEqual(c, PlatformSupport.Provides(XpPlatform.Headset) & c, c.ToString());
        }

        [Test]
        public void Web_HasNoSocketsNorFiles_DesktopHasBoth()
        {
            Assert.AreEqual(Capability.None, PlatformSupport.Provides(XpPlatform.Web) & (Capability.LanNet | Capability.LocalFiles));
            Assert.AreEqual(Capability.LanNet | Capability.LocalFiles,
                PlatformSupport.Provides(XpPlatform.Desktop) & (Capability.LanNet | Capability.LocalFiles | Capability.XrRig));
        }

        [Test]
        public void MissingRequired_IsUnsupported_MissingDegradable_IsDegraded()
        {
            var hands = PlatformSupport.Check("Hands", Capability.HandTracking, Capability.None, null, XpPlatform.Desktop);
            Assert.AreEqual(SupportLevel.Unsupported, hands.Level);
            Assert.AreEqual(Capability.HandTracking, hands.MissingRequired);

            var net = PlatformSupport.Check("Net", Capability.None, Capability.LanNet, "solo", XpPlatform.Web);
            Assert.AreEqual(SupportLevel.Degraded, net.Level);
            Assert.AreEqual(Capability.LanNet, net.Replaced);
            StringAssert.Contains("repli : solo", net.ToString());

            Assert.AreEqual(SupportLevel.Full,
                PlatformSupport.Check("Net", Capability.None, Capability.LanNet, "solo", XpPlatform.Desktop).Level);
        }

        [Test]
        public void CapabilityInBothLists_CountsAsRequired()
        {
            var s = PlatformSupport.Check("X", Capability.XrRig, Capability.XrRig, null, XpPlatform.Web);
            Assert.AreEqual(SupportLevel.Unsupported, s.Level);
        }

        [Test]
        public void KitDescriptors_DeclareTheirHeadsetNeeds()
        {
            ModuleDescriptor D(string id) => ModuleCatalog.All.First(d => d.Id == id);
            Assert.AreEqual(Capability.HandTracking, D("Hands.Physics").Requires);
            Assert.AreEqual(Capability.LanNet, D("Net").Degrades & Capability.LanNet);
            Assert.AreEqual(SupportLevel.Degraded, PlatformSupport.Check(D("Placement.Table"), XpPlatform.Web).Level);
            Assert.AreEqual(SupportLevel.Full, PlatformSupport.Check(D("Content"), XpPlatform.Web).Level);
            // Tout module est jouable au casque.
            foreach (var d in ModuleCatalog.All)
                Assert.AreNotEqual(SupportLevel.Unsupported, PlatformSupport.Check(d, XpPlatform.Headset).Level, d.Id);
        }

        [Test]
        public void BuildConfig_TargetsHeadsetByDefault_AndNeedsOneTarget()
        {
            var build = new BuildConfig();
            Assert.AreEqual(XpPlatform.Headset, build.Platforms);
            Assert.AreEqual(2, build.CurrentVersion);
            build.SetPlatforms(XpPlatform.None);
            StringAssert.StartsWith("Platforms", build.Validate());
            build.Upgrade(1);
            Assert.AreEqual(XpPlatform.Headset, build.Platforms, "une fiche v1 ne visait que le casque");
            build.SetPlatforms(XpPlatform.Desktop | XpPlatform.Web);
            Assert.IsNull(build.Validate());
        }

        [Test]
        public void PublishOrder_ActiveFirst_ThenHeadsetDesktopWeb()
        {
            CollectionAssert.AreEqual(new[] { XpPlatform.Web, XpPlatform.Headset, XpPlatform.Phone, XpPlatform.Desktop },
                XpDataPublishQueue.Order(XpPlatform.All, XpPlatform.Web));
            CollectionAssert.AreEqual(new[] { XpPlatform.Headset, XpPlatform.Web },
                XpDataPublishQueue.Order(XpPlatform.Headset | XpPlatform.Web, XpPlatform.Desktop));
        }

        [Test]
        public void Phone_PlanesNotRoomScan_HeadsetAndroidDataShared()
        {
            var phone = PlatformSupport.Provides(XpPlatform.Phone);
            Assert.AreNotEqual(Capability.None, phone & Capability.PlaneDetection);
            Assert.AreEqual(Capability.None, phone & (Capability.RoomScan | Capability.XrRig | Capability.HandTracking));
            Assert.AreEqual(UnityEditor.BuildTarget.Android, XpDataPublisher.TargetOf(XpPlatform.Phone));
            Assert.AreEqual(SupportLevel.Unsupported,
                PlatformSupport.Check("Hands", Capability.HandTracking, Capability.None, null, XpPlatform.Phone).Level);
        }

        [Test]
        public void Targets_MapBothWays()
        {
            foreach (var p in PlatformSupport.Each)
                Assert.AreEqual(p == XpPlatform.Phone ? XpPlatform.Headset : p, XpDataPublisher.PlatformOf(XpDataPublisher.TargetOf(p)));
            Assert.AreEqual(XpPlatform.None, XpDataPublisher.PlatformOf(UnityEditor.BuildTarget.iOS));
        }

        [Test]
        public void DataCaches_FilesKeepOnDisk_MemoryHasNoPath()
        {
            var mem = new Evaveo.MRKit.Flow.MemoryXpDataCache();
            Assert.IsNull(mem.Read("xps.json"));
            mem.Write("a/b.json", new byte[] { 1 });
            Assert.AreEqual(1, mem.Read("a/b.json")[0]);
            Assert.IsFalse(mem.LocalFiles);
            Assert.IsNull(mem.PathOf("a/b.json"));

            var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mrkit-cache-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var files = new Evaveo.MRKit.Flow.FileXpDataCache(root);
                files.Write("Hub/catalog_Hub.json", new byte[] { 7, 8 });
                Assert.IsTrue(System.IO.File.Exists(files.PathOf("Hub/catalog_Hub.json")));
                CollectionAssert.AreEqual(new byte[] { 7, 8 }, files.Read("Hub/catalog_Hub.json"));
                Assert.IsNull(files.Read("absent"));
            }
            finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true); }
        }

        [Test]
        public void Playable_IsWhereNoModuleBlocks()
        {
            ModuleDescriptor D(string id) => ModuleCatalog.All.First(d => d.Id == id);
            Assert.AreEqual(XpPlatform.All, PlatformSupport.Playable(new[] { D("Content"), D("Net") }));
            Assert.AreEqual(XpPlatform.Headset, PlatformSupport.Playable(new[] { D("Content"), D("Hands.Physics") }));
        }

        [Test]
        public void Supports_PublishedEntry_ReadsThePlatformManifest()
        {
            var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mrkit-pub-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var dir = System.IO.Path.Combine(root, "StandaloneWindows64");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "xps.json"),
                    "{\"xps\":[{\"id\":\"Rome\",\"version\":4,\"published\":\"2026-12-09 10:00\"}]}");
                Assert.AreEqual(4, Evaveo.MRKit.Editor.XpSupports.PublishedEntry(root, "Rome", XpPlatform.Desktop).version);
                Assert.IsNull(Evaveo.MRKit.Editor.XpSupports.PublishedEntry(root, "Egypte", XpPlatform.Desktop));
                Assert.IsNull(Evaveo.MRKit.Editor.XpSupports.PublishedEntry(root, "Rome", XpPlatform.Web));
            }
            finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true); }
        }

        [Test]
        public void Supports_Describe_SaysTargetPlayabilityAndPublication()
        {
            var line = new Evaveo.MRKit.Editor.XpSupports.Line
            {
                Platform = XpPlatform.Desktop, Targeted = true, Level = SupportLevel.Degraded, Note = "Net",
                Published = new Evaveo.MRKit.Flow.XpDataEntry { version = 3, published = "2026-12-09 10:00" },
            };
            var text = Evaveo.MRKit.Editor.XpSupports.Describe(line);
            StringAssert.Contains("jouable, dégradé (Net)", text);
            StringAssert.Contains("publié d3", text);
            StringAssert.Contains("republier", text);
            line.Targeted = false;
            StringAssert.Contains("non visé", Evaveo.MRKit.Editor.XpSupports.Describe(line));
        }
    }
}
