using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    /// <summary>Déroulé autonome sans présentateur : pas « auto », clé xp.lead, changements d'état venus d'ailleurs, gestes relayés.</summary>
    public class AutonomousTests
    {
        const string Json = @"{
  ""schemaVersion"": 1, ""board"": ""PF_Test"", ""participants"": ""act"",
  ""globals"": { ""epoque"": ""a"" },
  ""entities"": [
    { ""id"": ""claire"", ""guide"": {} },
    { ""id"": ""D01"" }, { ""id"": ""D02"" },
    { ""id"": ""q1"", ""quiz"": { ""question"": ""k.q"", ""answers"": [""k.a"", ""k.b""], ""right"": 0 } }
  ],
  ""scenario"": {
    ""steps"": [
      { ""id"": ""s01"", ""enter"": [ { ""do"": ""say"", ""entity"": ""claire"", ""lines"": ""l1, l2"" } ], ""auto"": { ""delay"": 2 } },
      { ""id"": ""s02"", ""enter"": [ { ""do"": ""openQuiz"", ""entity"": ""q1"" } ], ""auto"": { ""after"": ""quizAnswered"", ""delay"": 0 } },
      { ""id"": ""s03"", ""auto"": { ""delay"": 1, ""when"": ""always"" } },
      { ""id"": ""s04"", ""auto"": { ""points"": [""D01"", ""D02""], ""delay"": 0 } },
      { ""id"": ""s05"" }
    ],
    ""rules"": [
      { ""on"": ""stateChanged"", ""global"": ""epoque"", ""value"": ""b"", ""do"": [ { ""do"": ""goToStep"", ""step"": ""s04"" } ] }
    ]
  }
}";

        long m_Now = 1000;
        MemoryContentState m_State;
        ScenarioRunner m_Runner;
        ContentDocument m_Doc;

        [SetUp]
        public void SetUp()
        {
            m_Now = 1000;
            var r = ContentLoader.Load(Json);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            m_Doc = r.Document;
            m_State = new MemoryContentState(() => m_Now);
            m_Runner = new ScenarioRunner(m_Doc, m_State, () => "presenter");
            m_Runner.Begin();
        }

        [Test]
        public void Loader_ReadsAutoAndParticipants()
        {
            Assert.IsTrue(m_Doc.ParticipantsAct);
            var s01 = m_Doc.Scenario.FindStep("s01").Auto;
            Assert.AreEqual(2f, s01.Delay);
            Assert.IsNull(s01.After);
            Assert.IsFalse(s01.Always);
            Assert.AreEqual("quizAnswered", m_Doc.Scenario.FindStep("s02").Auto.After);
            Assert.IsTrue(m_Doc.Scenario.FindStep("s03").Auto.Always);
            CollectionAssert.AreEqual(new[] { "D01", "D02" }, m_Doc.Scenario.FindStep("s04").Auto.Points);
            Assert.IsNull(m_Doc.Scenario.FindStep("s05").Auto);
        }

        [Test]
        public void Loader_FlagsUnknownAutoTriggerAndWhen()
        {
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1, ""entities"": [], ""scenario"": { ""steps"": [
                { ""id"": ""x"", ""auto"": { ""after"": ""nope"", ""when"": ""sometimes"" } } ] } }");
            Assert.AreEqual(2, r.Problems.FindAll(p => p.Contains("auto")).Count, string.Join("\n", r.Problems));
        }

        [Test]
        public void Auto_MediaEnded_CountsAsSilence()
        {
            m_Runner.GoToStep("s03");
            m_State.Set(ContentKeys.Media, "D01");
            m_State.Set(ContentKeys.Playing, "1");
            Assert.IsFalse(m_Runner.Tick(), "un média joue");
            Assert.IsNull(m_State.Get(ContentKeys.AutoNext));
            m_Runner.MediaEnded("D01", "audio");
            Assert.AreNotEqual("1", m_State.Get(ContentKeys.Playing), "un média fini ne joue plus");
            Assert.IsFalse(m_Runner.Tick());
            m_Now += 1000;
            Assert.IsTrue(m_Runner.Tick());
            Assert.AreEqual("s04", m_State.Get(ContentKeys.Step));
        }

        [Test]
        public void Auto_WaitsForSilence_ThenDelay_ThenNext()
        {
            m_Runner.GoToStep("s01");
            Assert.IsFalse(m_Runner.Tick(), "un guide parle");
            Assert.IsNull(m_State.Get(ContentKeys.AutoNext));
            m_Runner.LineEnded("claire", "l1");
            m_Runner.LineEnded("claire", "l2");
            Assert.IsFalse(m_Runner.Tick());
            Assert.AreEqual("3000", m_State.Get(ContentKeys.AutoNext), "programmé à maintenant + 2 s");
            m_Now = 2999;
            Assert.IsFalse(m_Runner.Tick());
            m_Now = 3000;
            Assert.IsTrue(m_Runner.Tick());
            Assert.AreEqual("s02", m_State.Get(ContentKeys.Step));
            Assert.IsNull(m_State.Get(ContentKeys.AutoNext));
        }

        [Test]
        public void Auto_DoesNothingWhenAPresenterLeads()
        {
            m_State.Set(ContentKeys.Lead, "1");
            m_Runner.GoToStep("s01");
            m_Runner.LineEnded("claire", "l1");
            m_Runner.LineEnded("claire", "l2");
            m_Now = 100000;
            Assert.IsFalse(m_Runner.Tick());
            Assert.IsFalse(m_Runner.Tick());
            Assert.AreEqual("s01", m_State.Get(ContentKeys.Step));
        }

        [Test]
        public void Auto_Always_RunsEvenWhenLed()
        {
            m_State.Set(ContentKeys.Lead, "1");
            m_Runner.GoToStep("s03");
            m_Runner.Tick();
            m_Now += 1000;
            Assert.IsTrue(m_Runner.Tick());
            Assert.AreEqual("s04", m_State.Get(ContentKeys.Step));
        }

        [Test]
        public void Auto_After_WaitsForTheTriggerInTheStep()
        {
            m_Runner.Fire(ContentVocabulary.QuizAnswered, ("entity", "q1"), ("right", "true"));   // avant le pas : ne compte pas
            m_Runner.GoToStep("s02");
            Assert.IsFalse(m_Runner.Tick());
            Assert.IsFalse(m_Runner.Tick());
            Assert.AreEqual("s02", m_State.Get(ContentKeys.Step));
            m_Runner.Fire(ContentVocabulary.QuizAnswered, ("entity", "q1"), ("right", "false"));
            m_Runner.Tick();
            Assert.IsTrue(m_Runner.Tick());
            Assert.AreEqual("s03", m_State.Get(ContentKeys.Step));
        }

        [Test]
        public void Auto_Points_WaitsUntilEveryPointWasSeen()
        {
            m_Runner.GoToStep("s04");
            Assert.IsFalse(m_Runner.Tick());
            m_Runner.Select("D01");
            m_Runner.Tick();
            Assert.IsFalse(m_Runner.Tick(), "D02 pas encore vu");
            Assert.AreEqual("s04", m_State.Get(ContentKeys.Step));
            m_Runner.Select("D02");
            m_Runner.Tick();
            Assert.IsTrue(m_Runner.Tick());
            Assert.AreEqual("s05", m_State.Get(ContentKeys.Step));
        }

        [Test]
        public void Auto_Points_SeenBeforeTheStepDoNotCount()
        {
            m_Runner.GoToStep("s01");
            m_Runner.Select("D01");
            m_Runner.Select("D02");
            m_Runner.GoToStep("s04");
            m_Runner.Tick();
            Assert.IsFalse(m_Runner.Tick());
            Assert.AreEqual("s04", m_State.Get(ContentKeys.Step));
        }

        [Test]
        public void Loader_FlagsUnknownAutoPoint()
        {
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1, ""entities"": [], ""scenario"": { ""steps"": [
                { ""id"": ""x"", ""auto"": { ""points"": [""D99""] } } ] } }");
            Assert.IsTrue(r.Problems.Exists(p => p.Contains("D99")), string.Join("\n", r.Problems));
        }

        [Test]
        public void Point_GuideAimsAtAnEntity_ReleasedOnStepChange()
        {
            m_Runner.GoToStep("s01");
            m_Runner.Execute(Action("point", ("entity", "claire"), ("target", "D01")));
            Assert.AreEqual("D01", m_State.Get(ContentKeys.Pointing("claire")));
            m_Runner.Execute(Action("point", ("entity", "claire"), ("target", "")));
            Assert.IsNull(m_State.Get(ContentKeys.Pointing("claire")));
            m_Runner.Execute(Action("point", ("entity", "claire"), ("target", "D02")));
            m_Runner.GoToStep("s02");
            Assert.IsNull(m_State.Get(ContentKeys.Pointing("claire")), "le bras retombe au pas suivant");
        }

        [Test]
        public void Point_RejectsUnknownTargetAndNonGuide()
        {
            var problems = new List<string>();
            m_Runner.Problem += problems.Add;
            m_Runner.Execute(Action("point", ("entity", "claire"), ("target", "nope")));
            Assert.IsNull(m_State.Get(ContentKeys.Pointing("claire")));
            Assert.AreEqual(1, problems.Count);
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1, ""entities"": [ { ""id"": ""a"" }, { ""id"": ""g"", ""guide"": {} } ],
                ""scenario"": { ""steps"": [ { ""id"": ""x"", ""enter"": [ { ""do"": ""point"", ""entity"": ""a"", ""target"": ""g"" },
                { ""do"": ""point"", ""entity"": ""g"", ""target"": ""zz"" } ] } ] } }");
            Assert.AreEqual(2, r.Problems.FindAll(p => p.Contains("point")).Count, string.Join("\n", r.Problems));
        }

        [Test]
        public void Attention_PointsToSeeAndPointedTargets()
        {
            m_Runner.GoToStep("s04");
            CollectionAssert.AreEquivalent(new[] { "D01", "D02" }, ScenarioRunner.AttentionPoints(m_Doc, m_State));
            m_Runner.Select("D01");
            Assert.AreEqual("D01", m_State.Get(ContentKeys.Seen));
            CollectionAssert.AreEquivalent(new[] { "D02" }, ScenarioRunner.AttentionPoints(m_Doc, m_State));
            m_Runner.Execute(Action("point", ("entity", "claire"), ("target", "D01")));
            CollectionAssert.AreEquivalent(new[] { "D01", "D02" }, ScenarioRunner.AttentionPoints(m_Doc, m_State));
            m_Runner.GoToStep("s05");
            Assert.IsNull(m_State.Get(ContentKeys.Seen));
            Assert.IsEmpty(ScenarioRunner.AttentionPoints(m_Doc, m_State));
        }

        [Test]
        public void Auto_CancelsWhenSomeoneSpeaksAgain()
        {
            m_Runner.GoToStep("s01");
            m_Runner.LineEnded("claire", "l1");
            m_Runner.LineEnded("claire", "l2");
            m_Runner.Tick();
            Assert.IsNotNull(m_State.Get(ContentKeys.AutoNext));
            m_Runner.Execute(Action("say", ("entity", "claire"), ("line", "l3")));
            m_Runner.Tick();
            Assert.IsNull(m_State.Get(ContentKeys.AutoNext));
        }

        [Test]
        public void ExternalChange_OfAGlobal_FiresStateChanged_OnlyOnce()
        {
            m_Runner.GoToStep("s01");
            m_State.Set(ContentKeys.Global("epoque"), "b");   // le curseur, écrit hors du scénario
            m_Runner.ExternalChange(ContentKeys.Global("epoque"), "b");
            Assert.AreEqual("s04", m_State.Get(ContentKeys.Step));
            m_Runner.GoToStep("s01");
            m_Runner.ExternalChange(ContentKeys.Global("epoque"), "b");   // écho : déjà annoncé
            Assert.AreEqual("s01", m_State.Get(ContentKeys.Step));
        }

        [Test]
        public void ExternalChange_IgnoresEchoOfScenarioWrites_AndOtherKeys()
        {
            m_Runner.GoToStep("s01");
            m_Runner.Execute(Action("setState", ("global", "epoque"), ("value", "c")));
            m_Runner.ExternalChange(ContentKeys.Global("epoque"), "c");
            m_Runner.ExternalChange(ContentKeys.Step, "s04");
            m_Runner.ExternalChange(ContentKeys.Global("epoque"), "a");   // vrai retour à « a » : annoncé, aucune règle
            Assert.AreEqual("s01", m_State.Get(ContentKeys.Step));
        }

        [Test]
        public void Lead_IsAConditionKey()
        {
            Assert.AreEqual("0", ContentConditions.Read(m_State, "lead", null));
            m_State.Set(ContentKeys.Lead, "1");
            Assert.AreEqual("1", ContentConditions.Read(m_State, "lead", null));
        }

        [Test]
        public void Authority_UnledParticipantsMayChangeStatesButNotTheScenario()
        {
            Assert.IsFalse(ContentAuthority.AcceptFromParticipant(ContentKeys.Global("epoque"), led: true));
            Assert.IsTrue(ContentAuthority.AcceptFromParticipant(ContentKeys.Global("epoque"), led: false));
            Assert.IsTrue(ContentAuthority.AcceptFromParticipant(ContentKeys.State("porte"), led: false));
            Assert.IsFalse(ContentAuthority.AcceptFromParticipant(ContentKeys.Step, led: false));
            Assert.IsFalse(ContentAuthority.AcceptFromParticipant(ContentKeys.Lead, led: false));
            Assert.IsTrue(ContentAuthority.AcceptFromParticipant("p3d.pack", led: true));
        }

        [TestCase("select", "D01", null)]
        [TestCase("button", "next", "panel|with\\pipe")]
        [TestCase("quiz", "q1", "true")]
        public void Gestures_RoundTrip(string kind, string a, string b)
        {
            var line = ContentGestures.Encode(kind, a, b);
            Assert.IsTrue(ContentGestures.TryDecode(line, out var k, out var da, out var db));
            Assert.AreEqual(kind, k);
            Assert.AreEqual(a, da);
            Assert.AreEqual(b, db);
        }

        [Test]
        public void Gestures_RejectOtherLines()
        {
            Assert.IsFalse(ContentGestures.TryDecode("S|x|y", out _, out _, out _));
            Assert.IsFalse(ContentGestures.TryDecode("XG|dance|a|b", out _, out _, out _));
            Assert.IsFalse(ContentGestures.TryDecode("XG|select", out _, out _, out _));
        }

        static ContentAction Action(string name, params (string k, string v)[] args)
        {
            var json = "{\"do\":\"" + name + "\"";
            foreach (var (k, v) in args) json += ",\"" + k + "\":\"" + v + "\"";
            json += "}";
            var doc = ContentLoader.Load("{\"schemaVersion\":1,\"globals\":{\"epoque\":\"a\"},\"entities\":[{\"id\":\"claire\",\"guide\":{}}]," +
                                         "\"scenario\":{\"steps\":[{\"id\":\"x\",\"enter\":[" + json + "]}]}}").Document;
            return doc.Scenario.FindStep("x").Enter[0];
        }

        const string IfJson = @"{
  ""schemaVersion"": 1, ""board"": ""PF_Test"", ""globals"": { ""plongee"": ""on"" },
  ""entities"": [ { ""id"": ""D01"" }, { ""id"": ""D02"", ""touch"": { ""when"": ""used"" } } ],
  ""scenario"": {
    ""steps"": [ { ""id"": ""s01"", ""auto"": { ""delay"": 0, ""if"": { ""global.plongee"": ""!on"" } } }, { ""id"": ""s02"" } ],
    ""rules"": [ { ""on"": ""select"", ""entity"": ""D01"", ""if"": { ""step"": ""s02"" }, ""do"": [ { ""do"": ""closePanel"" } ] } ]
  }
}";

        [Test]
        public void Auto_WaitsForItsCondition_AndAnswersFollowsTheRules()
        {
            var r = ContentLoader.Load(IfJson);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            var state = new MemoryContentState(() => m_Now);
            var runner = new ScenarioRunner(r.Document, state, () => "presenter");
            runner.Begin();
            runner.GoToStep("s01");
            for (var i = 0; i < 3; i++) { m_Now += 5000; runner.Tick(); }
            Assert.AreEqual("s01", state.Get(ContentKeys.Step), "quelqu'un est en plongée : on n'avance pas");
            Assert.IsFalse(runner.Answers("D01"), "aucune règle ne répond dans ce pas");

            state.Set(ContentKeys.Global("plongee"), "off");
            for (var i = 0; i < 3; i++) { m_Now += 5000; runner.Tick(); }
            Assert.AreEqual("s02", state.Get(ContentKeys.Step));
            Assert.IsTrue(runner.Answers("D01"));
            Assert.IsFalse(runner.Answers("D02"), "personne ne l'écoute");
            Assert.IsTrue(TouchSpec.Read(r.Document.Find("D02")).OnlyWhenUsed);
            Assert.IsFalse(TouchSpec.Read(r.Document.Find("D01")).OnlyWhenUsed);
        }
    }
}
