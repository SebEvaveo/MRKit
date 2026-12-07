using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Localization.Editor;
using NUnit.Framework;

namespace Evaveo.MRKit.Localization.Tests
{
    public class LocGridTests
    {
        static readonly string[] k_Codes = { "en", "fr", "ar" };

        static LocGrid Make() => new(k_Codes, new[]
        {
            new LocGrid.Row("kit.ok", "Kit", true, new() { ["en"] = "OK", ["fr"] = "OK", ["ar"] = "" }),
            new LocGrid.Row("setup.start", "BuildYourPlate", false, new() { ["en"] = "Start", ["fr"] = "Commencer" }),
            new LocGrid.Row("play.ready", "BuildYourPlate", false, new() { ["en"] = "My plate is ready", ["fr"] = "" }),
        });

        [Test] public void Missing_CountsEmptyAndAbsent() => Assert.AreEqual(3, Make().Missing("ar"));
        [Test] public void Missing_French() => Assert.AreEqual(1, Make().Missing("fr"));
        [Test] public void Completion_English_IsFull() => Assert.AreEqual(1f, Make().Completion("en"));
        [Test] public void Completion_French_TwoThirds() => Assert.AreEqual(2f / 3f, Make().Completion("fr"), 1e-4);
        [Test] public void Completion_NoRows_IsFull() => Assert.AreEqual(1f, new LocGrid(k_Codes, new LocGrid.Row[0]).Completion("fr"));

        [Test]
        public void Filter_MissingIn_French() =>
            CollectionAssert.AreEqual(new[] { "play.ready" }, Make().Filter("fr").Select(r => r.Key).ToArray());

        [Test] public void Filter_Null_ReturnsAll() => Assert.AreEqual(3, Make().Filter(null).Count());

        [Test] public void KitRow_IsShared() => Assert.IsTrue(Make().Rows.First(r => r.Key == "kit.ok").Shared);

        [Test] public void IsMissing_Cell() => Assert.IsTrue(Make().Rows.First(r => r.Key == "kit.ok").IsMissing("ar"));
    }

    public class SheetMergeTests
    {
        static SheetMerge.Snapshot S(params (string key, string code, string value)[] cells)
        {
            var s = new SheetMerge.Snapshot();
            foreach (var (k, c, v) in cells)
                s[(k, c)] = v;
            return s;
        }

        [Test]
        public void OnlyLocalChanged_IsPushed()
        {
            var r = SheetMerge.Push(S(("a", "fr", "x")), S(("a", "fr", "y")), S(("a", "fr", "x")));
            Assert.AreEqual(1, r.ToPush.Count);
            Assert.AreEqual("y", r.ToPush[("a", "fr")]);
            Assert.IsEmpty(r.Conflicts);
        }

        [Test]
        public void OnlyRemoteChanged_NothingPushed()
        {
            var r = SheetMerge.Push(S(("a", "fr", "x")), S(("a", "fr", "x")), S(("a", "fr", "z")));
            Assert.IsEmpty(r.ToPush);
            Assert.IsEmpty(r.Conflicts);
        }

        [Test]
        public void BothChanged_IsConflict_NotPushed()
        {
            var r = SheetMerge.Push(S(("a", "fr", "x")), S(("a", "fr", "y")), S(("a", "fr", "z")));
            Assert.IsEmpty(r.ToPush);
            Assert.AreEqual(1, r.Conflicts.Count);
            Assert.AreEqual("y", r.Conflicts[0].Local);
            Assert.AreEqual("z", r.Conflicts[0].Remote);
        }

        [Test]
        public void BothChangedSame_NoConflict_NothingToPush()
        {
            var r = SheetMerge.Push(S(("a", "fr", "x")), S(("a", "fr", "y")), S(("a", "fr", "y")));
            Assert.IsEmpty(r.ToPush);
            Assert.IsEmpty(r.Conflicts);
        }

        [Test]
        public void NewLocalKey_IsPushed()
        {
            var r = SheetMerge.Push(S(), S(("b", "en", "New")), S());
            Assert.AreEqual("New", r.ToPush[("b", "en")]);
        }

        [Test]
        public void Columns_UnknownLanguage_Ignored()
        {
            var c = SheetMerge.ReadColumns(new[] { "key", "en", "fr", "de", "" }, new[] { "en", "fr", "ar" });
            Assert.AreEqual(0, c.KeyColumn);
            Assert.AreEqual(1, c.Languages["en"]);
            Assert.AreEqual(2, c.Languages["fr"]);
            CollectionAssert.AreEqual(new[] { "de" }, c.Ignored);
            CollectionAssert.AreEqual(new[] { "ar" }, c.Absent);
        }

        [Test]
        public void Columns_FrenchHeaders_AreRecognised()
        {
            var c = SheetMerge.ReadColumns(new[] { "Clé", "Écran", "Contexte", "EN (source)", "FR", "AR", "Statut" }, new[] { "en", "fr", "ar" });
            Assert.AreEqual(0, c.KeyColumn);
            Assert.AreEqual(3, c.Languages["en"]);
            Assert.AreEqual(4, c.Languages["fr"]);
            Assert.AreEqual(5, c.Languages["ar"]);
            CollectionAssert.AreEqual(new[] { "Écran", "Contexte", "Statut" }, c.Ignored);
        }

        [Test] public void Normalize_Key() => Assert.AreEqual("key", SheetMerge.Normalize(" Clé "));
        [Test] public void Normalize_LanguageWithNote() => Assert.AreEqual("en", SheetMerge.Normalize("EN (source)"));

        [Test]
        public void Columns_NoKey_IsMinusOne() =>
            Assert.AreEqual(-1, SheetMerge.ReadColumns(new[] { "en" }, new[] { "en" }).KeyColumn);
    }

    public class SheetColumnsAndReportTests
    {
        [Test]
        public void AddMissing_AppendsAfterHeader()
        {
            var c = SheetMerge.ReadColumns(new[] { "key", "en", "Notes" }, new[] { "en", "fr", "ar" });
            var added = SheetMerge.AddMissing(c, 3);
            CollectionAssert.AreEqual(new[] { ("fr", 3), ("ar", 4) }, added);
            Assert.AreEqual(3, c.Languages["fr"]);
            CollectionAssert.IsEmpty(c.Absent);
        }

        [Test]
        public void AddMissing_NothingAbsent_NoColumn() =>
            CollectionAssert.IsEmpty(SheetMerge.AddMissing(SheetMerge.ReadColumns(new[] { "key", "en" }, new[] { "en" }), 2));

        [Test]
        public void Report_Experis_EnglishShowsFrench()
        {
            var rows = new[]
            {
                new LocGrid.Row("a", "Experis", false, new Dictionary<string, string> { ["fr"] = "A", ["en"] = "" }),
                new LocGrid.Row("b", "Experis", false, new Dictionary<string, string> { ["fr"] = "", ["en"] = "" }),
            };
            var r = LocReport.Build(new[] { "fr", "en" }, code => LocRules.Chain(code, null, "fr", "en"), rows);
            Assert.AreEqual(1, r.Languages[0].Missing.Count);          // fr : b
            Assert.AreEqual(2, r.Languages[1].Missing.Count);          // en : a (→ fr), b (→ clé)
            Assert.AreEqual("fr", r.Languages[1].Missing[0].shownFrom);
            Assert.IsNull(r.Languages[1].Missing[1].shownFrom);
            CollectionAssert.AreEqual(new[] { ("Experis", "b") }, r.ShownAsKey);
            StringAssert.Contains("en (en → fr → clé)", r.Describe());
        }
    }
}
