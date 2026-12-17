using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    /// <summary>Relance d'un pas (<c>remind</c>), voix en file (<c>say</c> + <c>queue</c>) et sondage (<c>right: -1</c>).</summary>
    public class RemindQueuePollTests
    {
        const string Json = @"{
  ""schemaVersion"": 1, ""board"": ""PF_Test"",
  ""entities"": [
    { ""id"": ""claire"", ""guide"": {} }, { ""id"": ""sextus"", ""guide"": {} },
    { ""id"": ""D01"" },
    { ""id"": ""vote"", ""quiz"": { ""question"": ""k.q"", ""answers"": [""k.a"", ""k.b"", ""k.c""], ""right"": -1 } }
  ],
  ""globals"": { ""idee"": """" },
  ""scenario"": {
    ""steps"": [
      { ""id"": ""s01"", ""points"": [""D01""],
        ""remind"": { ""after"": 10, ""if"": { ""done"": ""!1"" }, ""do"": [ { ""do"": ""say"", ""entity"": ""claire"", ""line"": ""relance"" } ] } },
      { ""id"": ""s02"" }
    ],
    ""rules"": [
      { ""on"": ""quizAnswered"", ""entity"": ""vote"", ""answer"": ""2"", ""do"": [ { ""do"": ""setState"", ""global"": ""idee"", ""value"": ""c"" } ] },
      { ""on"": ""button"", ""id"": ""dire_a"", ""do"": [ { ""do"": ""say"", ""entity"": ""claire"", ""line"": ""a"" } ] },
      { ""on"": ""button"", ""id"": ""dire_b"", ""do"": [ { ""do"": ""say"", ""entity"": ""sextus"", ""line"": ""b"", ""queue"": ""true"" } ] }
    ]
  }
}";

        long m_Now;
        MemoryContentState m_State;
        ScenarioRunner m_Runner;

        [SetUp]
        public void SetUp()
        {
            m_Now = 1000;
            var r = ContentLoader.Load(Json);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            m_State = new MemoryContentState(() => m_Now);
            m_Runner = new ScenarioRunner(r.Document, m_State, () => "presenter");
            m_Runner.Begin();
            m_Runner.GoToStep("s01");
        }

        void Wait(long ms) { m_Now += ms; m_Runner.Tick(); }

        [Test]
        public void Remind_SaysAfterSilence_ThenRearms()
        {
            m_Runner.Tick();                       // arme le compte
            Wait(9000);
            Assert.IsNull(m_State.Get(ContentKeys.Line));
            Wait(1500);
            Assert.AreEqual("relance", m_State.Get(ContentKeys.Line));
            Assert.AreEqual("s01", m_State.Get(ContentKeys.Step), "une relance ne change jamais de pas");
        }

        [Test]
        public void Remind_GestureResetsCount_AndConditionStopsIt()
        {
            m_Runner.Tick();
            Wait(8000);
            m_Runner.Button("autre");               // geste : le compte repart
            m_Runner.Tick();
            Wait(8000);
            Assert.IsNull(m_State.Get(ContentKeys.Line));
            m_Runner.Select("D01");                 // point vu : done = 1, plus de relance
            m_Runner.Tick();
            Wait(60000);
            Assert.IsNull(m_State.Get(ContentKeys.Line));
        }

        [Test]
        public void SayQueue_WaitsForCurrentVoice()
        {
            m_Runner.Button("dire_a");
            m_Runner.Button("dire_b");
            Assert.AreEqual("a", m_State.Get(ContentKeys.Line), "la voix en cours n'est pas coupée");
            m_Runner.LineEnded("claire", "a");
            Assert.AreEqual("sextus", m_State.Get(ContentKeys.Speaker));
            Assert.AreEqual("b", m_State.Get(ContentKeys.Line));
        }

        [Test]
        public void Poll_AcceptsAnyAnswer_AndPassesIndex()
        {
            Assert.IsTrue(QuizSpec.Read(m_Runner.Document.Find("vote")).IsRight(1));
            m_Runner.Fire(ContentVocabulary.QuizAnswered, ("entity", "vote"), ("right", "true"), ("answer", "2"));
            Assert.AreEqual("c", m_State.Get(ContentKeys.Global("idee")));
        }

        [Test]
        public void Gesture_CarriesAnswerIndex()
        {
            Assert.IsTrue(ContentGestures.TryDecode(ContentGestures.Quiz("vote", true, 2), out _, out var a, out var b));
            Assert.AreEqual("vote", a);
            Assert.AreEqual("true:2", b);
        }
    }
}
