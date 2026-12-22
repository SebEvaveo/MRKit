using System;
using Evaveo.MRKit.Json;
using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Plateau3D.Tests
{
    public class MiniJsonTests
    {
        [Test]
        public void ParsesNestedValues()
        {
            var o = (Dictionary<string, object>)MiniJson.Parse("{\"a\":[1,2.5,-3e2],\"b\":{\"c\":\"x\\\"y\\u00e9\"},\"t\":true,\"n\":null}");
            var a = (List<object>)o["a"];
            Assert.AreEqual(3, a.Count);
            Assert.AreEqual(2.5, (double)a[1]);
            Assert.AreEqual(-300, (double)a[2]);
            Assert.AreEqual("x\"yé", MiniJson.Str(o["b"], "c"));
            Assert.AreEqual(true, o["t"]);
            Assert.IsNull(o["n"]);
        }

        [Test]
        public void RejectsBrokenJson()
        {
            Assert.Throws<FormatException>(() => MiniJson.Parse("{\"a\":}"));
            Assert.Throws<FormatException>(() => MiniJson.Parse("[1,2"));
            Assert.Throws<FormatException>(() => MiniJson.Parse("{} x"));
        }
    }

    public class AnchorStatesTests
    {
        [TestCase("transformé", AnchorState.Transforme)]
        [TestCase("Abandonne", AnchorState.Abandonne)]
        [TestCase(" vestige ", AnchorState.Vestige)]
        public void ParsesCarteStates(string raw, AnchorState expected)
        {
            Assert.IsTrue(AnchorStates.TryParse(raw, out var s));
            Assert.AreEqual(expected, s);
        }

        [Test]
        public void ChantierWallsKeepTheirBase()
        {
            // murs de 1 a 20 m, echelle 2, montes a 40 % : le bas reste a 1 (x2), le haut descend a 1 + 19 x 0,4
            float baseY = 1f, topY = 20f, s = 2f, k = 0.4f;
            var off = AnchorStates.WallBaseOffset(baseY, s, k);
            Assert.AreEqual(baseY * s, off + baseY * s * k, 1e-5f);
            Assert.AreEqual((baseY + (topY - baseY) * k) * s, off + topY * s * k, 1e-5f);
            Assert.AreEqual(0f, AnchorStates.WallBaseOffset(0f, s, k));
            Assert.AreEqual(0f, AnchorStates.WallBaseOffset(baseY, s, 1f));
        }

        [Test]
        public void UnknownStateIsRejected() => Assert.IsFalse(AnchorStates.TryParse("ruine", out _));

        [Test]
        public void LooksFollowTheRules()
        {
            Assert.AreEqual(Piece.None, AnchorStates.Look(AnchorState.Absent).Visible);
            var chantier = AnchorStates.Look(AnchorState.Chantier, 0.4f);
            Assert.IsTrue(chantier.Shows(Piece.Murs) && !chantier.Shows(Piece.Toit) && chantier.Scaffold);
            Assert.AreEqual(0.4f, chantier.WallHeight);
            Assert.IsTrue(AnchorStates.Look(AnchorState.Actif).Shows(Piece.Decor));
            Assert.IsFalse(AnchorStates.Look(AnchorState.Actif).Shows(Piece.Extra));
            Assert.IsTrue(AnchorStates.Look(AnchorState.Transforme).Shows(Piece.Extra));
            Assert.AreEqual(Wear.Dirty, AnchorStates.Look(AnchorState.Abandonne).Wear);
            var vestige = AnchorStates.Look(AnchorState.Vestige);
            Assert.AreEqual(Piece.Fondations, vestige.Visible);
            Assert.AreEqual(Wear.Ruin, vestige.Wear);
        }

        [TestCase("Temple_Murs", Piece.Murs)]
        [TestCase("Forum_Fondations", Piece.Fondations)]
        [TestCase("Murs", Piece.None)]
        [TestCase("Temple_MursHaut", Piece.None)]
        [TestCase("Temple_Murs_LOD0", Piece.Murs)]
        [TestCase("Temple_Toit_LOD12", Piece.Toit)]
        [TestCase("Temple_Murs_LODx", Piece.None)]
        public void PieceFromSuffix(string name, Piece expected) => Assert.AreEqual(expected, AnchorStates.PieceOf(name));

        [Test]
        public void Names()
        {
            Assert.AreEqual("ChateauEau", AnchorNames.Pascal("chateau_eau"));
            Assert.AreEqual("Anchor_BourgGaulois", AnchorNames.AnchorObject("bourg_gaulois"));
            Assert.AreEqual("PF_Forum_01", AnchorNames.Prefab("forum"));
            Assert.AreEqual("PF_BLK_Forum", AnchorNames.Blocking("forum"));
        }
    }

    public class CarteTests
    {
        const string Json = @"{
  ""id"": ""ville"", ""titre"": ""Ville"",
  ""echelle"": { ""denominateur"": 830, ""avertissement"": ""Agrandi."" },
  ""epoques"": [ { ""id"": ""a"", ""libelle"": ""A"" }, { ""id"": ""b"", ""libelle"": ""B"" } ],
  ""ancrages"": [
    { ""id"": ""forum"", ""etats"": { ""a"": ""chantier"", ""b"": ""actif"" }, ""echelle"": { ""facteur"": 1 } },
    { ""id"": ""domus"", ""etats"": { ""a"": ""absent"" }, ""echelle"": { ""facteur"": 2 } },
    { ""id"": ""port"", ""etats"": { ""a"": ""actif"", ""b"": ""ruine"" } }
  ]
}";

        [Test]
        public void ReadsEpochsAnchorsAndScale()
        {
            var c = Carte.Parse(Json);
            Assert.AreEqual(830, c.Denominator);
            Assert.AreEqual("Agrandi.", c.ScaleNotice);
            Assert.AreEqual(2, c.Epochs.Count);
            Assert.AreEqual(3, c.Anchors.Count);
            Assert.AreEqual(AnchorState.Chantier, c.StateOf("forum", "a"));
            Assert.AreEqual(AnchorState.Actif, c.StateOf("forum", "b"));
            Assert.AreEqual(2, c.Find("domus").Factor);
            Assert.AreEqual(1, c.Find("port").Factor);
        }

        [Test]
        public void ReportsMissingAndUnknownStates()
        {
            var c = Carte.Parse(Json);
            Assert.AreEqual(2, c.Problems.Count, string.Join(" / ", c.Problems));
            Assert.AreEqual(AnchorState.Absent, c.StateOf("domus", "b"));
            Assert.AreEqual(AnchorState.Absent, c.StateOf("inconnu", "a"));
            Assert.AreEqual(AnchorState.Absent, c.StateOf("forum", "z"));
        }
    }
}

namespace Evaveo.MRKit.Plateau3D.Tests
{
    public class PackTests
    {
        const string Json = @"{
  ""id"": ""decouverte"", ""titre"": ""Découverte"", ""duree_min"": 20, ""question_fil_rouge"": ""Pourquoi ?"",
  ""objectifs"": [ { ""id"": ""O1"", ""texte"": ""Comprendre"" } ],
  ""deroule"": { ""avant"": { ""duree_min"": 2, ""texte"": ""Réunir"" },
                ""etapes"": [ { ""titre"": ""Avant Rome"", ""duree_min"": 3, ""epoque"": ""gaulois"", ""points"": [""D01""], ""consigne"": ""Observer"" } ],
                ""apres"": { ""texte"": ""Bilan"" } },
  ""points"": [ { ""id"": ""D01"", ""ancrage"": ""bourg_gaulois"", ""titre"": ""Bourg"", ""texte"": ""Texte"",
                 ""chiffre_cle"": { ""valeur"": ""200 hectares"", ""legende"": ""surface"", ""fait"": ""F38"" },
                 ""faits"": [""F38"", ""F39""], ""media"": { ""type"": ""video_360"", ""duree_s"": 8, ""description"": ""Vue"" },
                 ""voix_off"": ""Voix"", ""epoques"": [""gaulois""],
                 ""questions"": [ { ""question"": ""Q ?"", ""reponse"": ""R."" } ],
                 ""quiz"": { ""question"": ""Quiz ?"", ""choix"": [""a"", ""b"", ""c""], ""reponse"": 1, ""fait"": ""F38"", ""explication"": ""Parce que."" } },
               { ""id"": ""D02"", ""ancrage"": ""forum"", ""titre"": ""Forum"", ""chiffre_cle"": null, ""epoques"": [] } ],
  ""quiz"": [ { ""question"": ""Fin ?"", ""choix"": [""x"", ""y""], ""reponse"": 0, ""fait"": ""F40"" } ]
}";

        [Test]
        public void ReadsPointsStepsAndQuiz()
        {
            var p = Pack.Parse(Json);
            Assert.AreEqual(20, p.Minutes);
            Assert.AreEqual(2, p.Points.Count);
            var d = p.Find("D01");
            Assert.AreEqual("200 hectares", d.KeyFigure);
            Assert.AreEqual("video_360", d.MediaType);
            Assert.AreEqual(8, d.MediaSeconds);
            Assert.IsTrue(d.VisibleAt("gaulois"));
            Assert.IsFalse(d.VisibleAt("apogee"));
            Assert.IsTrue(p.Find("D02").VisibleAt("apogee"), "sans époque = toujours");
            Assert.IsNull(p.Find("D02").KeyFigure);
            Assert.AreEqual(1, d.Quiz.Answer);
            Assert.AreEqual(3, d.Quiz.Choices.Count);
            Assert.AreEqual(("Q ?", "R."), d.Questions[0]);
            Assert.AreEqual("Observer", p.Steps[0].Instruction);
            Assert.AreEqual("Réunir", p.Before);
            Assert.AreEqual(1, p.FinalQuiz.Count);
            CollectionAssert.AreEquivalent(new[] { "F38", "F39", "F40" }, p.AllFacts());
        }

        [Test]
        public void FactsReadiness()
        {
            var f = Facts.Parse(@"{ ""faits"": [
              { ""id"": ""F1"", ""statut"": ""source"", ""valide_par"": ""Expert"" },
              { ""id"": ""F2"", ""statut"": ""source"", ""valide_par"": null },
              { ""id"": ""F3"", ""statut"": ""source_faible"", ""valide_par"": ""Expert"" } ] }");
            Assert.IsTrue(f.AllReady(new[] { "F1" }));
            Assert.IsFalse(f.AllReady(new[] { "F1", "F2" }));
            Assert.IsFalse(f.AllReady(new[] { "F3" }));
            Assert.IsFalse(f.AllReady(new[] { "F9" }), "inconnu = pas prêt");
        }
    }

    public class CartelTextTests
    {
        [Test]
        public void ShortTextIsOnePage()
        {
            var pages = CartelText.Paginate("  Une   phrase.\n Deux. ");
            Assert.AreEqual(new List<string> { "Une phrase. Deux." }, pages);
        }

        [Test]
        public void EmptyTextIsOneEmptyPage()
        {
            Assert.AreEqual(new List<string> { "" }, CartelText.Paginate(null));
        }

        [Test]
        public void CutsAtSentenceEnds()
        {
            var s = new string('a', 30) + ". " + new string('b', 30) + ". " + new string('c', 30) + ".";
            var pages = CartelText.Paginate(s, 70);
            Assert.AreEqual(2, pages.Count);
            Assert.AreEqual(new string('a', 30) + ". " + new string('b', 30) + ".", pages[0]);
            Assert.AreEqual(new string('c', 30) + ".", pages[1]);
            foreach (var p in pages) Assert.LessOrEqual(p.Length, 70);
        }

        [Test]
        public void BriefPutsTheFirstSentenceAlone()
        {
            Assert.AreEqual(new List<string> { "Le forum est la grande place de la ville.", "Deux. Trois !" },
                CartelText.PaginateBrief(" Le forum est la  grande place de la ville. Deux. Trois ! "));
            Assert.AreEqual(new List<string> { "Pas de comédiens. On vient voir des chasses.", "À Nîmes." },
                CartelText.PaginateBrief("Pas de comédiens. On vient voir des chasses. À Nîmes."), "phrase trop courte : la suivante avec");
            Assert.AreEqual(new List<string> { "Une seule." }, CartelText.PaginateBrief("Une seule."));
            Assert.AreEqual(new List<string> { "" }, CartelText.PaginateBrief(null));
        }

        [Test]
        public void LongSentenceCutsBetweenWords()
        {
            var words = new List<string>();
            for (var i = 0; i < 40; i++) words.Add("mot" + i);
            var text = string.Join(" ", words);
            var pages = CartelText.Paginate(text, 50);
            Assert.Greater(pages.Count, 1);
            foreach (var p in pages) Assert.LessOrEqual(p.Length, 50);
            Assert.AreEqual(text, string.Join(" ", pages), "aucun mot perdu");
        }

        [Test]
        public void SourcesAndWorkingVersion()
        {
            var facts = Facts.Parse(@"{ ""faits"": [
              { ""id"": ""F1"", ""statut"": ""source"", ""valide_par"": ""Expert"", ""source"": { ""titre"": ""Livre A"" } },
              { ""id"": ""F2"", ""statut"": ""source"", ""valide_par"": null, ""source"": { ""titre"": ""Livre B"" } },
              { ""id"": ""F3"", ""statut"": ""source"", ""valide_par"": ""Expert"", ""source"": { ""titre"": ""Livre A"" } } ] }");
            var point = new Pack.Point { KeyFigureFact = "F3" };
            point.Facts.Add("F1");
            CollectionAssert.AreEqual(new[] { "F1", "F3" }, CartelText.CitedFacts(point));
            CollectionAssert.AreEqual(new[] { "Livre A" }, CartelText.Sources(point, facts));
            Assert.IsFalse(CartelText.IsWorkingVersion(point, facts));
            point.Facts.Add("F2");
            Assert.IsTrue(CartelText.IsWorkingVersion(point, facts));
            Assert.IsTrue(CartelText.IsWorkingVersion(point, null), "sans base de faits = version de travail");
        }
    }
}
