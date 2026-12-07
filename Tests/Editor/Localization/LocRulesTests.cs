using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Localization.Tests
{
    public class LocRulesTests
    {
        static readonly string[] k_Available = { "en", "fr" };

        [Test] public void Arabic_IsRightToLeft() => Assert.IsTrue(LocRules.IsRtl("ar"));
        [Test] public void French_IsLeftToRight() => Assert.IsFalse(LocRules.IsRtl("fr"));
        [Test] public void Null_IsLeftToRight() => Assert.IsFalse(LocRules.IsRtl(null));

        [Test] public void Resolve_Unknown_FallsBackToEnglish() => Assert.AreEqual("en", LocRules.Resolve("xx", k_Available));
        [Test] public void Resolve_Known_KeepsIt() => Assert.AreEqual("fr", LocRules.Resolve("fr", k_Available));
        [Test] public void Resolve_Null_IsEnglish() => Assert.AreEqual("en", LocRules.Resolve(null, k_Available));

        [Test] public void Pick_Empty_UsesEnglish() => Assert.AreEqual("Start", LocRules.Pick("", "Start", "setup.start"));
        [Test] public void Pick_NothingAtAll_ShowsKey() => Assert.AreEqual("k", LocRules.Pick(null, null, "k"));
        [Test] public void Pick_Value_Wins() => Assert.AreEqual("Commencer", LocRules.Pick("Commencer", "Start", "setup.start"));

        [Test]
        public void Fill_ReplacesNamedHole() =>
            Assert.AreEqual("Lentils is…", LocRules.Fill("{food} is…", new Dictionary<string, object> { ["food"] = "Lentils" }));

        [Test]
        public void Fill_UnknownHole_StaysAsIs() =>
            Assert.AreEqual("{season} ok", LocRules.Fill("{season} ok", new Dictionary<string, object> { ["food"] = "x" }));

        [Test] public void Fill_NoArgs_Unchanged() => Assert.AreEqual("{a}", LocRules.Fill("{a}", null));
    }

    public class LocCatalogTests
    {
        static LocCatalog Make()
        {
            var c = new LocCatalog();
            c.Set("en", "Kit", new Dictionary<string, string> { ["kit.ok"] = "OK", ["kit.back"] = "Back" });
            c.Set("fr", "Kit", new Dictionary<string, string> { ["kit.ok"] = "D'accord", ["kit.back"] = "" });
            return c;
        }

        [Test] public void Lookup_InLanguage() => Assert.AreEqual("D'accord", Make().Lookup("fr", "Kit", "kit.ok"));
        [Test] public void Lookup_EmptyCell_FallsBackToEnglish() => Assert.AreEqual("Back", Make().Lookup("fr", "Kit", "kit.back"));
        [Test] public void Lookup_MissingKey_ReturnsKey() => Assert.AreEqual("kit.nope", Make().Lookup("fr", "Kit", "kit.nope"));
        [Test] public void Lookup_UnloadedTable_ReturnsKey() => Assert.AreEqual("x", Make().Lookup("fr", "Other", "x"));
        [Test]
        public void Lookup_WrittenInOneLanguage_FallsBackOnIt()
        {
            // Experis : only French is written; an English or Chinese headset gets the French text, not the key.
            var c = new LocCatalog();
            c.Set("en", "Xp", new Dictionary<string, string>());
            c.Set("fr", "Xp", new Dictionary<string, string> { ["xp.title"] = "Pôle 1" });
            Assert.AreEqual("Pôle 1", c.Lookup("en", "Xp", "xp.title"));
            Assert.AreEqual("Pôle 1", c.Lookup("ar", "Xp", "xp.title"));
            Assert.IsTrue(c.Contains("Xp", "xp.title"));
            Assert.IsTrue(c.IsEmpty("en", "Xp"));
            Assert.IsFalse(c.IsEmpty("fr", "Xp"));
        }

        [Test] public void Has_ReportsLoadedTables() { var c = Make(); Assert.IsTrue(c.Has("fr", "Kit")); Assert.IsFalse(c.Has("ar", "Kit")); }

        [Test]
        public void Ready_NeedsSourceAndCurrentLanguage()
        {
            var c = new LocCatalog();
            c.Set("fr", "Kit", new Dictionary<string, string>());
            Assert.IsFalse(c.Ready("fr", "Kit"));   // Anglais (source) pas encore là.
            c.Set("en", "Kit", new Dictionary<string, string>());
            Assert.IsTrue(c.Ready("fr", "Kit"));
            Assert.IsTrue(c.Ready("en", "Kit"));
            Assert.IsFalse(c.Ready("ar", "Kit"));
            Assert.IsFalse(c.Ready("fr", "Other"));
        }
    }
}
