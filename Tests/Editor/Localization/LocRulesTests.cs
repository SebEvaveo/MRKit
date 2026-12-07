using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Localization.Tests
{
    public class LocRulesTests
    {
        static readonly string[] k_Available = { "en", "fr" };

        [SetUp, TearDown] public void Clean() => LocRules.Register(null, null);

        [Test] public void Arabic_IsRightToLeft_ByCulture() => Assert.IsTrue(LocRules.IsRtl("ar"));
        [Test] public void French_IsLeftToRight() => Assert.IsFalse(LocRules.IsRtl("fr"));
        [Test] public void Null_IsLeftToRight() => Assert.IsFalse(LocRules.IsRtl(null));

        [Test]
        public void Registered_LanguageData_Wins()
        {
            LocRules.Register(new[] { new LanguageInfo("xx", "Ixx", true), new LanguageInfo("ar", "عربي", false) }, "fr");
            Assert.IsTrue(LocRules.IsRtl("xx"));
            Assert.IsFalse(LocRules.IsRtl("ar"));
            Assert.AreEqual("Ixx", LocRules.NativeName("xx"));
            Assert.AreEqual("fr", LocRules.Source);
        }

        [Test] public void NativeName_FromCulture() => Assert.AreEqual("Français", LocRules.NativeName("fr"));
        [Test] public void NativeName_Unknown_IsCode() => Assert.AreEqual("zz-zz-zz", LocRules.NativeName("zz-zz-zz"));
        [Test] public void Register_NoSource_IsEnglish() => Assert.AreEqual("en", LocRules.Source);

        [Test] public void ParseCodes_TrimsAndDedups() => CollectionAssert.AreEqual(new[] { "fr", "en", "ar" }, LocRules.ParseCodes(" fr, en;ar  fr "));
        [Test] public void ParseCodes_Empty() => CollectionAssert.IsEmpty(LocRules.ParseCodes("  "));

        [Test]
        public void Offered_KeepsProjectOrder_AndDropsUnknown() =>
            CollectionAssert.AreEqual(new[] { "en", "ar" }, LocRules.Offered(new[] { "en", "fr", "ar" }, new[] { "ar", "zz", "en" }));

        [Test] public void Offered_Empty_IsAll() => CollectionAssert.AreEqual(new[] { "en", "fr" }, LocRules.Offered(k_Available, new string[0]));
        [Test] public void Offered_NoneKnown_IsAll() => CollectionAssert.AreEqual(new[] { "en", "fr" }, LocRules.Offered(k_Available, new[] { "zz" }));

        [Test]
        public void Chain_Experis_EnglishHeadset_FallsOnFrench() =>
            CollectionAssert.AreEqual(new[] { "en", "fr" }, LocRules.Chain("en", null, "fr", "en"));

        [Test]
        public void Chain_Order_NoDuplicates() =>
            CollectionAssert.AreEqual(new[] { "ar", "en", "fr" }, LocRules.Chain("ar", new[] { "en", "ar", "" }, "fr", "en"));

        [Test]
        public void Start_Choice_SavedWins() =>
            Assert.AreEqual("fr", LocRules.StartLanguage(LanguageMode.Choice, "fr", "en", "ar", "en", new[] { "en", "fr", "ar" }));

        [Test]
        public void Start_Choice_SavedNotOffered_Default() =>
            Assert.AreEqual("en", LocRules.StartLanguage(LanguageMode.Choice, "el", "en", "ar", "fr", new[] { "en", "fr", "ar" }));

        [Test]
        public void Start_Choice_NoDefault_SystemThenAuthored()
        {
            Assert.AreEqual("ar", LocRules.StartLanguage(LanguageMode.Choice, null, "", "ar", "fr", new[] { "en", "fr", "ar" }));
            Assert.AreEqual("fr", LocRules.StartLanguage(LanguageMode.Choice, null, "", "zh", "fr", new[] { "en", "fr", "ar" }));
        }

        [Test]
        public void Start_Forced_IgnoresSavedAndSystem() =>
            Assert.AreEqual("fr", LocRules.StartLanguage(LanguageMode.Forced, "en", "fr", "en", "en", new[] { "en", "fr" }));

        [Test]
        public void Start_System_BeatsSaved() =>
            Assert.AreEqual("ar", LocRules.StartLanguage(LanguageMode.System, "fr", "en", "ar", "en", new[] { "en", "fr", "ar" }));

        [Test]
        public void Start_NothingFits_FirstOffered() =>
            Assert.AreEqual("fr", LocRules.StartLanguage(LanguageMode.Choice, "xx", "yy", "zz", "ww", new[] { "fr", "en" }));

        [Test] public void Resolve_Unknown_FallsBackToFirst() => Assert.AreEqual("en", LocRules.Resolve("xx", k_Available));
        [Test] public void Resolve_Known_KeepsIt() => Assert.AreEqual("fr", LocRules.Resolve("fr", k_Available));

        [Test] public void Pick_Empty_UsesFallback() => Assert.AreEqual("Start", LocRules.Pick("", "Start", "setup.start"));
        [Test] public void Pick_NothingAtAll_ShowsKey() => Assert.AreEqual("k", LocRules.Pick(null, null, "k"));
        [Test] public void Pick_List_FirstNonEmpty() => Assert.AreEqual("b", LocRules.Pick(new[] { null, "", "b", "c" }, "k"));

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

        static readonly string[] k_FrEn = { "fr", "en" };

        [Test] public void Lookup_InLanguage() => Assert.AreEqual("D'accord", Make().Lookup(k_FrEn, "Kit", "kit.ok"));
        [Test] public void Lookup_EmptyCell_FollowsChain() => Assert.AreEqual("Back", Make().Lookup(k_FrEn, "Kit", "kit.back"));
        [Test] public void Lookup_MissingKey_ReturnsKey() => Assert.AreEqual("kit.nope", Make().Lookup(k_FrEn, "Kit", "kit.nope"));
        [Test] public void Lookup_UnloadedTable_ReturnsKey() => Assert.AreEqual("x", Make().Lookup(k_FrEn, "Other", "x"));

        [Test]
        public void Lookup_OutsideChain_NeverUsed()
        {
            var c = new LocCatalog();
            c.Set("en", "Xp", new Dictionary<string, string>());
            c.Set("fr", "Xp", new Dictionary<string, string> { ["xp.title"] = "Pôle 1" });
            Assert.AreEqual("xp.title", c.Lookup(new[] { "en" }, "Xp", "xp.title"));
            // Experis: written in French (authored = fr), an English headset follows en → fr.
            Assert.AreEqual("Pôle 1", c.Lookup(new[] { "en", "fr" }, "Xp", "xp.title"));
            Assert.AreEqual("Pôle 1", c.Find(new[] { "en", "fr" }, "Xp", "xp.title", out var from));
            Assert.AreEqual("fr", from);
        }

        [Test] public void Has_ReportsLoadedTables() { var c = Make(); Assert.IsTrue(c.Has("fr", "Kit")); Assert.IsFalse(c.Has("ar", "Kit")); }

        [Test]
        public void Ready_NeedsTheWholeChain()
        {
            var c = new LocCatalog();
            c.Set("fr", "Kit", new Dictionary<string, string>());
            Assert.IsFalse(c.Ready(k_FrEn, "Kit"));
            c.Set("en", "Kit", new Dictionary<string, string>());
            Assert.IsTrue(c.Ready(k_FrEn, "Kit"));
            Assert.IsFalse(c.Ready(new[] { "ar", "en" }, "Kit"));
            Assert.IsFalse(c.Ready(k_FrEn, "Other"));
        }
    }

    public class LocalizationConfigTests
    {
        [Test]
        public void Upgrade_FromV1_KeepsBehaviour()
        {
            var c = new LocalizationConfig();
            c.Upgrade(1);
            CollectionAssert.IsEmpty(c.Languages);
            Assert.AreEqual(LanguageMode.Choice, c.Mode);
            CollectionAssert.IsEmpty(c.Fallback);
            Assert.AreEqual(2, c.CurrentVersion);
            Assert.IsNull(c.Validate());
        }

        [Test]
        public void Profile_FontOverride()
        {
            var p = new LocProfile(null, "fr", null, LanguageMode.Choice, null, new[] { new LanguageFont { Code = "ar" } });
            Assert.IsTrue(p.FontFor("ar").HasValue);
            Assert.IsFalse(p.FontFor("fr").HasValue);
        }
    }
}
