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
    }
}
