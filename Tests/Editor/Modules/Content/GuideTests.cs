using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    /// <summary>Guides parlants : say / stopSay, file de répliques, lineEnd, visibilité.</summary>
    public class GuideTests
    {
        const string Json = @"{
  ""schemaVersion"": 1, ""board"": ""PF_Test"",
  ""entities"": [
    { ""id"": ""claire"", ""guide"": {} },
    { ""id"": ""sextus"", ""guide"": { ""visible"": true } },
    { ""id"": ""forum"", ""poi"": { ""label"": ""k.forum"" } }
  ],
  ""scenario"": {
    ""steps"": [
      { ""id"": ""s01"", ""enter"": [ { ""do"": ""say"", ""entity"": ""claire"", ""lines"": ""a, b ,c"" } ],
        ""exit"": [ { ""do"": ""stopSay"" } ] },
      { ""id"": ""s02"" }
    ],
    ""rules"": [
      { ""on"": ""lineEnd"", ""entity"": ""claire"", ""last"": ""true"", ""do"": [ { ""do"": ""setState"", ""global"": ""done"", ""value"": ""1"" } ] }
    ]
  }
}";

        long m_Now = 1000;
        ContentDocument m_Doc;
        MemoryContentState m_State;
        ScenarioRunner m_Runner;
        List<string> m_Problems;

        [SetUp]
        public void SetUp()
        {
            var r = ContentLoader.Load(Json);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            m_Doc = r.Document;
            m_State = new MemoryContentState(() => m_Now);
            m_Runner = new ScenarioRunner(m_Doc, m_State, () => "presenter");
            m_Problems = new List<string>();
            m_Runner.Problem += m_Problems.Add;
        }

        [Test]
        public void Say_PlaysQueueInOrder_ThenFiresLastLineEnd()
        {
            m_Runner.GoToStep("s01");
            Assert.AreEqual("claire", m_State.Get(ContentKeys.Speaker));
            Assert.AreEqual("a", m_State.Get(ContentKeys.Line));
            Assert.AreEqual("b,c", m_State.Get(ContentKeys.LineQueue));
            Assert.AreEqual("1000", m_State.Get(ContentKeys.LineStart));

            m_Now = 4000;
            m_Runner.LineEnded("claire", "a");
            Assert.AreEqual("b", m_State.Get(ContentKeys.Line));
            Assert.AreEqual("4000", m_State.Get(ContentKeys.LineStart));
            Assert.IsNull(m_State.Get(ContentKeys.Global("done")));

            m_Runner.LineEnded("claire", "b");
            m_Runner.LineEnded("claire", "c");
            Assert.IsNull(m_State.Get(ContentKeys.Speaker));
            Assert.IsNull(m_State.Get(ContentKeys.Line));
            Assert.AreEqual("1", m_State.Get(ContentKeys.Global("done")));
            CollectionAssert.IsEmpty(m_Problems);
        }

        [Test]
        public void LineEnded_ForAnotherLine_IsIgnored()
        {
            m_Runner.GoToStep("s01");
            m_Runner.LineEnded("claire", "b");
            m_Runner.LineEnded("sextus", "a");
            Assert.AreEqual("a", m_State.Get(ContentKeys.Line));
        }

        [Test]
        public void StepExit_StopSay_ClearsSpeech()
        {
            m_Runner.GoToStep("s01");
            m_Runner.GoToStep("s02");
            Assert.IsNull(m_State.Get(ContentKeys.Speaker));
            Assert.IsNull(m_State.Get(ContentKeys.LineQueue));
            Assert.IsNull(m_State.Get(ContentKeys.LineStart));
        }

        [Test]
        public void Say_OnEntityWithoutGuide_IsAProblem()
        {
            m_Runner.Execute(new ContentAction { Do = ContentVocabulary.Say, Args = new Dictionary<string, string> { ["entity"] = "forum", ["line"] = "a" } });
            Assert.IsNull(m_State.Get(ContentKeys.Speaker));
            Assert.AreEqual(1, m_Problems.Count);
        }

        [Test]
        public void Loader_RejectsSayWithoutGuideOrLines()
        {
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1, ""board"": ""PF_Test"", ""entities"": [ { ""id"": ""forum"", ""poi"": {} }, { ""id"": ""claire"", ""guide"": {} } ],
  ""scenario"": { ""start"": [ { ""do"": ""say"", ""entity"": ""forum"", ""line"": ""a"" }, { ""do"": ""say"", ""entity"": ""claire"" } ] } }");
            Assert.AreEqual(2, r.Problems.Count, string.Join("\n", r.Problems));
        }

        [Test]
        public void Visibility_SpeakingOrDefault_ShowHideWin()
        {
            var claire = m_Doc.Find("claire");
            var sextus = m_Doc.Find("sextus");
            Assert.IsFalse(GuideSpec.IsVisible(claire, m_State));
            Assert.IsTrue(GuideSpec.IsVisible(sextus, m_State));

            m_Runner.GoToStep("s01");
            Assert.IsTrue(GuideSpec.IsVisible(claire, m_State));

            m_State.Set(ContentKeys.Visible("claire"), "0");
            Assert.IsFalse(GuideSpec.IsVisible(claire, m_State));
            m_State.Set(ContentKeys.Visible("sextus"), "0");
            Assert.IsFalse(GuideSpec.IsVisible(sextus, m_State));
        }

        [Test]
        public void Lines_SplitsAndTrims()
        {
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, GuideSpec.Lines(" a,b , ,c "));
            CollectionAssert.IsEmpty(GuideSpec.Lines(null));
        }
    }
}
