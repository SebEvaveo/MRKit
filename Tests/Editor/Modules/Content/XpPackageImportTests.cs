using System.Collections.Generic;
using Evaveo.MRKit.Content.Import;
using Evaveo.MRKit.Json;
using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    /// <summary>Import d'un paquet du storyboard : conversion vers le contenu Kit et fusion des retouches locales.</summary>
    public sealed class XpPackageImportTests
    {
        const string Generated = @"{
  ""schemaVersion"": 1, ""generator"": ""storyboard-plateau3d"", ""board"": ""PF_SOLAIRE_Board"", ""texts"": ""SOLAIRE"",
  ""entities"": [
    { ""id"": ""ari"", ""uid"": ""p1"", ""anchor"": ""Anchor_Aristarque"", ""prefab"": ""PF_Aristarque"", ""name"": ""UI_PERSO_ARI_NOM"", ""place"": ""gauche"", ""tags"": [""personnage""] },
    { ""id"": ""soleil"", ""uid"": ""a2"", ""anchor"": ""Anchor_Soleil"", ""prefab"": null, ""tags"": [""objet""] }
  ],
  ""scenario"": {
    ""start"": [ { ""do"": ""show"", ""entity"": ""ari"" }, { ""do"": ""setState"", ""entity"": ""soleil"", ""value"": ""halo"" } ],
    ""steps"": [ { ""id"": ""sc01"", ""uid"": ""s1"", ""title"": ""UI_SC01_TITRE"", ""duration"": 90, ""voices"": [""VO_SC01_ARI_01""], ""enter"": [ { ""do"": ""openPanel"" } ], ""exit"": [] } ],
    ""rules"": [
      { ""uid"": ""i1"", ""on"": ""quizAnswered"", ""entity"": ""quiz"", ""if"": { ""step"": ""sc01"", ""answer"": 2 }, ""do"": [ { ""do"": ""show"", ""entity"": ""ari"" }, { ""do"": ""addScore"", ""value"": 2 } ] },
      { ""uid"": ""i2"", ""do"": [ { ""do"": ""next"" } ] }
    ]
  }
}";

        [Test]
        public void Conversion_GivesContentTheKitReadsWithoutProblems()
        {
            var notes = new List<string>();
            var content = StoryboardContent.Convert(Generated, "Solaire", notes);
            var r = ContentLoader.Load(MiniJsonWriter.Write(content));
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            Assert.AreEqual("Solaire", r.Document.Texts);
            CollectionAssert.AreEqual(new[] { "halo" }, r.Document.Find("soleil").StateValues, "états tirés des setState");
            Assert.AreEqual(1, r.Document.Scenario.Rules.Count, "règle sans déclencheur écartée");
            var rule = r.Document.Scenario.Rules[0];
            Assert.AreEqual("2", rule.Filters["answer"], "condition hors état = filtre du déclencheur");
            Assert.AreEqual("sc01", rule.If.Checks["step"]);
            Assert.AreEqual(1, rule.Do.Count, "action inconnue écartée");
            Assert.IsTrue(notes.Exists(n => n.Contains("addScore")));
        }

        [Test]
        public void Merge_ById_RemovesAndReplaces()
        {
            var a = MiniJson.Parse(@"{ ""board"": ""A"", ""entities"": [ { ""id"": ""x"", ""tags"": [""t""] }, { ""id"": ""y"" } ], ""globals"": { ""g"": 1 } }");
            var b = MiniJson.Parse(@"{ ""entities"": [ { ""id"": ""x"", ""poi"": {} }, { ""id"": ""y"", ""$remove"": true }, { ""id"": ""z"" } ], ""globals"": null }");
            var m = (Dictionary<string, object>)ContentMerge.Merge(a, b);
            var ents = (List<object>)m["entities"];
            Assert.AreEqual(2, ents.Count);
            Assert.IsTrue(((Dictionary<string, object>)ents[0]).ContainsKey("poi"));
            Assert.IsTrue(((Dictionary<string, object>)ents[0]).ContainsKey("tags"));
            Assert.AreEqual("z", ((Dictionary<string, object>)ents[1])["id"]);
            Assert.IsFalse(m.ContainsKey("globals"));
        }

        [Test]
        public void IdFromCode_FollowsXpIdRule()
        {
            Assert.AreEqual("SOL01", XpPackagePlan.IdFromCode("SOL-01"));
            Assert.AreEqual("Xp3Dtour", XpPackagePlan.IdFromCode("3D tour"));
            Assert.IsNull(XpPackagePlan.IdFromCode("--"));
        }

        [Test]
        public void Conversion_NamesTheStudioBoardAndKeepsGlobals()
        {
            var notes = new List<string>();
            var content = StoryboardContent.Convert(@"{ ""globals"": { ""systeme"": ""normal"" }, ""entities"": [], ""scenario"": {} }", "Solaire", notes);
            Assert.AreEqual("PF_Solaire_Board", content["board"], "maquette créée par le Studio");
            var r = ContentLoader.Load(MiniJsonWriter.Write(content));
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            Assert.AreEqual("normal", r.Document.Globals["systeme"]);
        }

        [Test]
        public void Board_ReadsAnchorsWithPlaceSizeAndPieces()
        {
            var notes = new List<string>();
            var a = XpBoardImport.ReadAnchors(@"{ ""anchors"": [
  { ""id"": ""forum"", ""anchor"": ""Anchor_Forum"", ""prefab"": ""PF_Forum_01"", ""position"": [0.2, 0, -0.1], ""rotation"": 90, ""scale"": 0.02,
    ""size"": [60, 12, 40], ""pieces"": [""Fondations"", ""Murs"", ""Toit""] },
  { ""id"": ""soleil"", ""anchor"": ""Anchor_Soleil"" },
  { ""id"": ""bis"", ""anchor"": ""Anchor_Forum"" } ] }", notes);
            Assert.AreEqual(2, a.Count, "ancrage en double écarté");
            Assert.AreEqual(new UnityEngine.Vector3(0.2f, 0, -0.1f), a[0].Position);
            Assert.AreEqual(90f, a[0].Rotation);
            Assert.AreEqual(0.02f, a[0].Scale);
            Assert.AreEqual(new UnityEngine.Vector3(60, 12, 40), a[0].Size);
            CollectionAssert.AreEqual(new[] { "Fondations", "Murs", "Toit" }, a[0].Pieces);
            Assert.AreEqual("PF_BLK_Soleil", a[1].Blocking, "blocking nommé d'après l'ancrage");
            Assert.IsTrue(a[0].HasPosition);
            Assert.IsFalse(a[1].HasPosition, "sans position : placé dans Unity, jamais déplacé par l'import");
            Assert.AreEqual(1f, a[1].Scale);
            Assert.AreEqual(1, notes.Count);
        }

        [Test]
        public void Fiche_ReadsPaletteAndModules()
        {
            CollectionAssert.AreEqual(new[] { "#0F1730", "#F2B84B", "#F6F1E7" }, XpBoardImport.Palette("#0F1730, #F2B84B ; #F6F1E7, rouge"));
            var xp = (Dictionary<string, object>)MiniJson.Parse(@"{ ""modules"": ""Net, Colocation ; VR, Net"" }");
            CollectionAssert.AreEqual(new[] { "Net", "Colocation", "VR" }, XpBoardImport.Modules(xp));
        }

        [Test]
        public void Conversion_KeepsButtonFiltersAndControlBars()
        {
            var notes = new List<string>();
            var content = StoryboardContent.Convert(@"{ ""entities"": [ { ""id"": ""sc01"", ""anchor"": ""."", ""panel"": { ""title"": ""UI_SC01_TITRE"" } } ],
  ""scenario"": { ""steps"": [ { ""id"": ""sc01"", ""entity"": ""sc01"", ""enter"": [ { ""do"": ""openPanel"" } ], ""exit"": [] } ],
    ""rules"": [ { ""on"": ""button"", ""id"": ""sc01"", ""do"": [ { ""do"": ""goToStep"", ""step"": ""sc01"" } ] },
                 { ""on"": ""stepEnter"", ""step"": ""*"", ""do"": [ { ""do"": ""closeCard"" } ] } ] },
  ""controlPanels"": [ { ""bar"": ""Barre Presentateur"", ""buttons"": [ { ""id"": ""sc01"", ""label"": ""UI_SC01_TITRE"", ""for"": ""presenter"" } ] } ] }", "Solaire", notes);
            var r = ContentLoader.Load(MiniJsonWriter.Write(content));
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            Assert.AreEqual("sc01", r.Document.Scenario.Rules[0].Filters["id"], "filtre du bouton gardé");
            Assert.AreEqual("*", r.Document.Scenario.Rules[1].Filters["step"]);
            Assert.IsTrue(content.ContainsKey("controlPanels"), "barres de contrôle gardées");
        }

        [Test]
        public void Voices_ConcatJoinsSameFormatWithSilenceAndRefusesMixed()
        {
            byte[] Wave(int rate, int samples)
            {
                var pcm = new Wav.Pcm { Rate = rate, Channels = 1, Bits = 16, Data = new byte[samples * 2] };
                return Wav.Concat(new[] { pcm }, 0f);
            }
            var a = Wav.Parse(Wave(22050, 100));
            var b = Wav.Parse(Wave(22050, 50));
            Assert.AreEqual(22050, a.Rate);
            Assert.AreEqual(200, a.Data.Length);
            var joined = Wav.Parse(Wav.Concat(new[] { a, b }, 0.1f));
            Assert.AreEqual((100 + 50 + 2205) * 2, joined.Data.Length, "répliques + silence de 0,1 s");
            Assert.IsNull(Wav.Concat(new[] { a, Wav.Parse(Wave(44100, 10)) }, 0.1f), "formats différents : pas d'assemblage");
        }

        [Test]
        public void Voices_SignChangesWithTextOrVoiceAndMarkIsHidden()
        {
            var s = XpImportVoices.Sign("sapi", "Hortense", "Bonjour");
            Assert.AreEqual(s, XpImportVoices.Sign("sapi", "Hortense", "Bonjour"));
            Assert.AreNotEqual(s, XpImportVoices.Sign("sapi", "Hortense", "Bonsoir"));
            Assert.AreNotEqual(s, XpImportVoices.Sign("sapi", "Paul", "Bonjour"));
            Assert.AreEqual("Voix/fr/.tts/VO_SC01_fr.sig", XpImportVoices.Mark("Voix/fr/VO_SC01_fr.wav"));
        }

        [Test]
        public void StoryboardLink_SummaryKeepsHeadAndWarnings()
        {
            var r = StoryboardLink.Summary("OK XP créée : A\nCréé : x\nATTENTION voix en « el » non générées\nScène : y");
            StringAssert.StartsWith("OK XP créée : A", r);
            StringAssert.Contains("1 point(s) à reprendre", r);
            StringAssert.Contains("ATTENTION voix", r);
            StringAssert.DoesNotContain("Scène : y", r);
        }

        [Test]
        public void Theme_TokensFromStoryboardFields()
        {
            Assert.IsNull(XpBoardImport.MrTheme((Dictionary<string, object>)MiniJson.Parse(@"{ ""palette"": ""#DAA520"" }")), "la palette de DA ne fait pas un thème");
            var t = XpBoardImport.MrTheme((Dictionary<string, object>)MiniJson.Parse(
                @"{ ""ui_fond"": ""#181A1F"", ""ui_fond_opacite"": 78, ""ui_texte"": ""#F4F5F7"", ""ui_accent"": ""#DAA520"" }"));
            Assert.AreEqual(11, t.Count);
            Assert.AreEqual("rgba(24, 26, 31, 0.78)", t["--mr-base"]);
            Assert.AreEqual("#F4F5F7", t["--mr-text"]);
            Assert.AreEqual("rgba(244, 245, 247, 0.72)", t["--mr-text-soft"]);
            Assert.AreEqual("#DAA520", t["--mr-accent"]);
            Assert.AreEqual("#1A1A1A", t["--mr-accent-text"], "accent clair : texte foncé");
        }
    }
}
