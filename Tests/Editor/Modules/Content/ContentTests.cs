using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    /// <summary>Un mini-Experis : deux pôles, un pas par pôle, un toit à deux états, une 360 dans une zone.</summary>
    static class Sample
    {
        public const string Json = @"{
  ""schemaVersion"": 1,
  ""board"": ""PF_Site"",
  ""tags"": [""sites"", ""acces""],
  ""globals"": { ""season"": ""summer"" },
  ""entities"": [
    { ""id"": ""quais"", ""tags"": [""sites""], ""poi"": { ""label"": ""k.quais"" }, ""panel"": { ""title"": ""k.quais"" },
      ""children"": [ { ""id"": ""quais_360"", ""anchor"": ""Point 360"", ""media"": { ""clip"": ""01_Quais"", ""kind"": ""360"" } } ] },
    { ""id"": ""stock"", ""tags"": [""sites""], ""poi"": { ""label"": ""k.stock"" } },
    { ""id"": ""roof"", ""anchor"": ""LOOK_POI_Roof"", ""states"": { ""values"": [""closed"", ""open""] } },
    { ""id"": ""khufu"", ""states"": { ""values"": [""closed"", ""cut""], ""selectToggles"": true } }
  ],
  ""scenario"": {
    ""start"": [ { ""do"": ""show"", ""entity"": ""quais"" } ],
    ""steps"": [
      { ""id"": ""quais"", ""entity"": ""quais"",
        ""enter"": [ { ""do"": ""focus"" }, { ""do"": ""openPanel"" }, { ""do"": ""setState"", ""entity"": ""roof"", ""value"": ""open"" } ],
        ""exit"":  [ { ""do"": ""closePanel"" }, { ""do"": ""unfocus"" }, { ""do"": ""setState"", ""entity"": ""roof"", ""value"": ""closed"" } ] },
      { ""id"": ""stock"", ""entity"": ""stock"", ""enter"": [ { ""do"": ""openPanel"" } ], ""exit"": [ { ""do"": ""closePanel"" } ] }
    ],
    ""rules"": [
      { ""on"": ""select"", ""entity"": ""quais"", ""do"": [ { ""do"": ""goToStep"", ""step"": ""$entity"" } ] },
      { ""on"": ""select"", ""entity"": ""stock"", ""do"": [ { ""do"": ""goToStep"", ""step"": ""$entity"" } ] },
      { ""on"": ""select"", ""entity"": ""quais_360"", ""do"": [ { ""do"": ""playMedia"" } ] },
      { ""on"": ""mediaEnd"", ""kind"": ""360"", ""do"": [ { ""do"": ""stopMedia"" }, { ""do"": ""openPanel"", ""entity"": ""$focus"" } ] },
      { ""on"": ""button"", ""id"": ""close"", ""do"": [ { ""do"": ""endTour"" } ] },
      { ""on"": ""button"", ""id"": ""mode"", ""if"": { ""mode"": ""presentation"" }, ""do"": [ { ""do"": ""setMode"", ""mode"": ""free"" } ] },
      { ""on"": ""stateChanged"", ""entity"": ""khufu"", ""if"": { ""state.khufu"": ""cut"" }, ""do"": [ { ""do"": ""setState"", ""global"": ""season"", ""value"": ""winter"" } ] }
    ]
  }
}";

        public static ContentDocument Doc()
        {
            var r = ContentLoader.Load(Json);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            return r.Document;
        }
    }

    public class ContentLoaderTests
    {
        [Test]
        public void Loads_EntitiesChildrenAndScenario()
        {
            var doc = Sample.Doc();
            Assert.AreEqual("PF_Site", doc.Board);
            Assert.AreEqual(4, doc.Entities.Count);
            Assert.AreEqual(5, doc.AllEntities.Count());
            Assert.AreEqual("Anchor_Quais", doc.Find("quais").Anchor);
            Assert.AreEqual("Point 360", doc.Find("quais_360").Anchor);
            Assert.AreSame(doc.Find("quais"), doc.Find("quais_360").Parent);
            Assert.IsTrue(doc.Find("quais").Has("panel"));
            Assert.AreEqual("closed", doc.Find("roof").InitialState);
            Assert.IsTrue(doc.Find("khufu").SelectToggles);
            Assert.AreEqual(2, doc.Scenario.Steps.Count);
            Assert.AreEqual(7, doc.Scenario.Rules.Count);
        }

        [Test]
        public void Pascal_FollowsPlateau3DConvention()
        {
            Assert.AreEqual("ChateauEau", ContentLoader.Pascal("chateau_eau"));
            Assert.AreEqual("Forum", ContentLoader.Pascal("forum"));
        }

        [TestCase("{", "JSON")]
        [TestCase("[]", "objet")]
        [TestCase("{\"board\":\"B\"}", "schemaVersion")]
        [TestCase("{\"schemaVersion\":99,\"board\":\"B\"}", "mettre à jour")]
        public void Unreadable_GivesNoDocument(string json, string expected)
        {
            var r = ContentLoader.Load(json);
            Assert.IsNull(r.Document);
            StringAssert.Contains(expected, string.Join("\n", r.Problems));
        }

        [Test]
        public void Problems_AreListed_NotThrown()
        {
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1,
              ""entities"": [ { ""id"": ""a"", ""wobble"": {} }, { ""id"": ""a"" },
                              { ""id"": ""s"", ""states"": { ""values"": [""x""], ""initial"": ""y"" } } ],
              ""scenario"": {
                ""steps"": [ { ""id"": ""p"", ""entity"": ""ghost"" } ],
                ""rules"": [ { ""on"": ""explode"", ""do"": [ { ""do"": ""fly"" }, { ""do"": ""script"", ""fn"": ""f"" },
                             { ""do"": ""goToStep"", ""step"": ""nowhere"" }, { ""do"": ""setState"", ""entity"": ""s"", ""value"": ""z"" } ],
                             ""if"": { ""weather"": ""x"" } } ] } }");
            var all = string.Join("\n", r.Problems);
            Assert.IsNotNull(r.Document);
            StringAssert.Contains("maquette manquante", all);
            StringAssert.Contains("composant inconnu « wobble »", all);
            StringAssert.Contains("« a » en double", all);
            StringAssert.Contains("état initial « y »", all);
            StringAssert.Contains("entité « ghost » inconnue", all);
            StringAssert.Contains("déclencheur inconnu « explode »", all);
            StringAssert.Contains("action inconnue « fly »", all);
            StringAssert.Contains("« script » réservée", all);
            StringAssert.Contains("pas inconnu « nowhere »", all);
            StringAssert.Contains("état « z »", all);
            StringAssert.Contains("condition inconnue « weather »", all);
        }
    }

    public class ScenarioRunnerTests
    {
        ContentDocument m_Doc;
        MemoryContentState m_State;
        ScenarioRunner m_Runner;
        List<string> m_Problems;
        long m_Now;

        [SetUp]
        public void SetUp()
        {
            m_Doc = Sample.Doc();
            m_Now = 1000;
            m_State = new MemoryContentState(() => m_Now);
            m_Runner = new ScenarioRunner(m_Doc, m_State, () => "presenter");
            m_Problems = new List<string>();
            m_Runner.Problem += m_Problems.Add;
        }

        [TearDown]
        public void NoProblems() => Assert.IsEmpty(m_Problems, string.Join("\n", m_Problems));

        [Test]
        public void Begin_SetsInitialStates_AndPlaysStartOnce()
        {
            m_Runner.Begin();
            Assert.AreEqual("summer", m_State.Get("g.season"));
            Assert.AreEqual("closed", m_State.Get("s.roof"));
            Assert.AreEqual("1", m_State.Get("v.quais"));
            Assert.AreEqual("1", m_State.Get(ContentKeys.Started));

            // Reprise d'hôte : les valeurs en place et le départ ne sont pas rejoués.
            m_State.Set("v.quais", "0");
            m_State.Set("s.roof", "open");
            new ScenarioRunner(m_Doc, m_State).Begin();
            Assert.AreEqual("0", m_State.Get("v.quais"));
            Assert.AreEqual("open", m_State.Get("s.roof"));
        }

        [Test]
        public void Select_GoesToStep_RunsEnterActions()
        {
            m_Runner.Begin();
            m_Runner.Select("quais");
            Assert.AreEqual("quais", m_State.Get(ContentKeys.Step));
            Assert.AreEqual("quais", m_State.Get(ContentKeys.Focus));
            Assert.AreEqual("1", m_State.Get(ContentKeys.Zoom));
            Assert.AreEqual("quais", m_State.Get(ContentKeys.Panel));
            Assert.AreEqual("open", m_State.Get("s.roof"));
        }

        [Test]
        public void ChangingStep_RunsExitBeforeEnter()
        {
            m_Runner.Begin();
            m_Runner.Select("quais");
            var order = new List<string>();
            m_State.Changed += (k, v) => order.Add(k + "=" + v);
            m_Runner.Select("stock");
            Assert.AreEqual("stock", m_State.Get(ContentKeys.Step));
            Assert.AreEqual("stock", m_State.Get(ContentKeys.Panel));
            Assert.IsNull(m_State.Get(ContentKeys.Focus));
            Assert.AreEqual("closed", m_State.Get("s.roof"));
            Assert.Less(order.IndexOf("xp.panel="), order.IndexOf("xp.step=stock"));
            Assert.Less(order.IndexOf("xp.step=stock"), order.IndexOf("xp.panel=stock"));
        }

        [Test]
        public void NextPrevious_WalkTheSteps_AndEndTourCloses()
        {
            m_Runner.Begin();
            m_Runner.Execute(new ContentAction { Do = ContentVocabulary.Next });
            Assert.AreEqual("quais", m_State.Get(ContentKeys.Step));
            m_Runner.Execute(new ContentAction { Do = ContentVocabulary.Next });
            Assert.AreEqual("stock", m_State.Get(ContentKeys.Step));
            m_Runner.Execute(new ContentAction { Do = ContentVocabulary.Previous });
            Assert.AreEqual("quais", m_State.Get(ContentKeys.Step));
            m_Runner.Button("close");
            Assert.IsNull(m_State.Get(ContentKeys.Step));
            Assert.IsNull(m_State.Get(ContentKeys.Panel));
            Assert.AreEqual("closed", m_State.Get("s.roof"));
        }

        [Test]
        public void Media_StartsOnSharedClock_AndEndReopensPanelOfFocus()
        {
            m_Runner.Begin();
            m_Runner.Select("quais");
            m_Now = 5000;
            m_Runner.Select("quais_360");
            Assert.AreEqual("quais_360", m_State.Get(ContentKeys.Media));
            Assert.AreEqual("5000", m_State.Get(ContentKeys.MediaStart));
            Assert.AreEqual("1", m_State.Get(ContentKeys.Playing));
            m_State.Set(ContentKeys.Panel, null);
            m_Runner.MediaEnded("quais_360", "360");
            Assert.IsNull(m_State.Get(ContentKeys.Media));
            Assert.AreEqual("quais", m_State.Get(ContentKeys.Panel));
        }

        [Test]
        public void SelectToggles_CyclesState_AndStateChangedRuleSeesNewValue()
        {
            m_Runner.Begin();
            m_Runner.Select("khufu");
            Assert.AreEqual("cut", m_State.Get("s.khufu"));
            Assert.AreEqual("winter", m_State.Get("g.season"));
            m_Runner.Select("khufu");
            Assert.AreEqual("closed", m_State.Get("s.khufu"));
        }

        [Test]
        public void Condition_GuardsRule()
        {
            m_Runner.Begin();
            m_Runner.Button("mode");
            Assert.AreEqual(ContentKeys.ModeFree, m_State.Get(ContentKeys.Mode));
            m_State.Set(ContentKeys.Mode, ContentKeys.ModeFree);
            m_Runner.Button("mode");   // déjà en Libre : la règle ne s'applique pas
            Assert.AreEqual(ContentKeys.ModeFree, m_State.Get(ContentKeys.Mode));
        }

        [Test]
        public void Loop_IsCut_AndReported()
        {
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1, ""board"": ""B"", ""entities"": [ { ""id"": ""a"" } ],
              ""scenario"": { ""steps"": [ { ""id"": ""x"" }, { ""id"": ""y"" } ],
                ""rules"": [ { ""on"": ""stepEnter"", ""step"": ""x"", ""do"": [ { ""do"": ""goToStep"", ""step"": ""y"" } ] },
                             { ""on"": ""stepEnter"", ""step"": ""y"", ""do"": [ { ""do"": ""goToStep"", ""step"": ""x"" } ] } ] } }");
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            var runner = new ScenarioRunner(r.Document, new MemoryContentState());
            var problems = new List<string>();
            runner.Problem += problems.Add;
            runner.GoToStep("x");
            StringAssert.Contains("boucle coupée", string.Join("\n", problems));
        }

        [Test]
        public void UnknownEntity_IsReported_NotThrown()
        {
            m_Runner.Select("ghost");
            Assert.AreEqual(1, m_Problems.Count);
            m_Problems.Clear();
        }
    }

    public class ContentStateRouterTests
    {
        [Test]
        public void FreeMode_KeepsLocalView_AndPresentationDiscardsIt()
        {
            var shared = new MemoryContentState();
            shared.Set(ContentKeys.Step, "quais");
            var router = new ContentStateRouter(shared);
            router.Track(new[] { ContentKeys.Step });
            var seen = new List<string>();
            router.Changed += (k, v) => seen.Add(k + "=" + v);

            shared.Set(ContentKeys.Mode, ContentKeys.ModeFree);
            Assert.IsTrue(router.IsFree);
            Assert.AreEqual("quais", router.Get(ContentKeys.Step), "la vue locale part de la vue partagée");

            router.Set(ContentKeys.Step, "stock");
            Assert.AreEqual("stock", router.Get(ContentKeys.Step));
            Assert.AreEqual("quais", shared.Get(ContentKeys.Step), "rien ne part sur le réseau en Libre");

            shared.Set(ContentKeys.Step, "other");   // le présentateur bouge : pas d'effet sur la vue locale
            Assert.AreEqual("stock", router.Get(ContentKeys.Step));

            shared.Set(ContentKeys.Mode, null);
            Assert.IsFalse(router.IsFree);
            Assert.AreEqual("other", router.Get(ContentKeys.Step));
            CollectionAssert.Contains(seen, "xp.step=other");
        }

        [Test]
        public void ModeKey_StaysShared()
        {
            var shared = new MemoryContentState();
            shared.Set(ContentKeys.Mode, ContentKeys.ModeFree);
            var router = new ContentStateRouter(shared);
            router.Set(ContentKeys.Mode, null);
            Assert.IsNull(shared.Get(ContentKeys.Mode));
            Assert.IsFalse(router.IsFree);
        }
    }

    public class ContentAuthorityTests
    {
        [Test]
        public void OnlyPresenter_Acts_InPresentation()
        {
            Assert.IsTrue(ContentAuthority.CanAct(isPresenter: true, free: false));
            Assert.IsFalse(ContentAuthority.CanAct(isPresenter: false, free: false));
            Assert.IsTrue(ContentAuthority.CanAct(isPresenter: false, free: true));
        }

        [Test]
        public void Participant_NeverWritesContentKeys()
        {
            Assert.IsFalse(ContentAuthority.AcceptFromParticipant(ContentKeys.Step));
            Assert.IsFalse(ContentAuthority.AcceptFromParticipant("s.roof"));
            Assert.IsTrue(ContentAuthority.AcceptFromParticipant("other.key"));
        }

        [Test]
        public void IsValid_ChecksAgainstContent()
        {
            var doc = Sample.Doc();
            Assert.IsTrue(ContentAuthority.IsValid(doc, ContentKeys.Step, "quais"));
            Assert.IsFalse(ContentAuthority.IsValid(doc, ContentKeys.Step, "ghost"));
            Assert.IsTrue(ContentAuthority.IsValid(doc, ContentKeys.Step, null));
            Assert.IsTrue(ContentAuthority.IsValid(doc, "s.roof", "open"));
            Assert.IsFalse(ContentAuthority.IsValid(doc, "s.roof", "half"));
            Assert.IsTrue(ContentAuthority.IsValid(doc, ContentKeys.Filter, "acces"));
            Assert.IsFalse(ContentAuthority.IsValid(doc, ContentKeys.Filter, "nope"));
            Assert.IsFalse(ContentAuthority.IsValid(doc, ContentKeys.Zoom, "-1"));
            Assert.IsTrue(ContentAuthority.IsValid(doc, "g.season", "winter"));
            Assert.IsFalse(ContentAuthority.IsValid(doc, "g.weather", "rain"));
        }
    }
}
