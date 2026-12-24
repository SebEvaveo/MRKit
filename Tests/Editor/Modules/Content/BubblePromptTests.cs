using System.Linq;
using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    /// <summary>Consigne et réponses dans la bulle, réplique passée d'un toucher.</summary>
    public class BubblePromptTests
    {
        const string Json = @"{ ""schemaVersion"": 1, ""entities"": [
            { ""id"": ""ari"", ""anchor"": ""."", ""guide"": {} }, { ""id"": ""q"", ""anchor"": ""."", ""quiz"": { ""question"": ""x"", ""answers"": [""a"", ""b""], ""right"": 0 } } ],
          ""controlPanel"": { ""bar"": ""B"", ""hints"": [ { ""when"": { ""step"": ""ask"" }, ""text"": ""h.ask"" }, { ""when"": { ""step"": ""slow"" }, ""text"": ""h.slow"" }, { ""when"": { ""step"": ""fast"" }, ""text"": ""h.fast"" } ],
            ""buttons"": [ { ""id"": ""yes"", ""for"": ""actors"", ""bubble"": true, ""when"": { ""step"": ""ask"" } },
              { ""id"": ""no"", ""for"": ""actors"", ""bubble"": { ""line"": """" }, ""when"": { ""step"": ""ask"" } },
              { ""id"": ""next"", ""for"": ""actors"" } ] },
          ""scenario"": { ""start"": [ { ""do"": ""goToStep"", ""step"": ""ask"" } ], ""steps"": [
            { ""id"": ""ask"", ""enter"": [ { ""do"": ""say"", ""entity"": ""ari"", ""lines"": ""L1, L2"" } ], ""exit"": [ { ""do"": ""stopSay"" } ] },
            { ""id"": ""slow"", ""auto"": { ""delay"": 6, ""when"": ""always"" } },
            { ""id"": ""fast"", ""auto"": { ""delay"": 0.5, ""when"": ""always"" } },
            { ""id"": ""end"" } ],
            ""rules"": [ { ""on"": ""lineEnd"", ""entity"": ""ari"", ""line"": ""L2"", ""do"": [ { ""do"": ""openQuiz"", ""entity"": ""q"" } ] } ] } }";

        ContentDocument m_Doc;
        MemoryContentState m_State;
        ScenarioRunner m_Runner;
        ContentPrompt m_Prompt;
        long m_Now;
        ContentControls Controls => m_Doc.ControlPanels[0];

        [SetUp]
        public void SetUp()
        {
            var load = ContentLoader.Load(Json);
            Assert.IsNotNull(load.Document, string.Join("\n", load.Problems));
            m_Doc = load.Document;
            m_Now = 1000;
            m_State = new MemoryContentState(() => m_Now);
            m_Runner = new ScenarioRunner(m_Doc, m_State);
            m_Prompt = new ContentPrompt();
            m_Runner.Begin();
        }

        string Hint(string onScreen = null) => m_Prompt.Hint(Controls, m_Doc, m_State, "presenter", onScreen);
        string Choices() => string.Join(",", ContentPrompt.Choices(Controls, m_State, true, true, "presenter").Select(b => b.Id));

        [Test]
        public void OnlyMarkedButtonsGoToTheBubbleAndTheBarKeepsAll()
        {
            Assert.AreEqual("yes", Choices(), "« no » attend la fin de la voix");
            m_Runner.LineEnded("ari", "L1");
            m_Runner.LineEnded("ari", "L2");
            Assert.AreEqual("yes,no", Choices());
            Assert.AreEqual(3, Controls.Visible(m_State, true, true, "presenter").Count);
        }

        [Test]
        public void AStepWithAReminderKeepsItsHint()
        {
            Assert.IsFalse(ContentPrompt.Waits(m_Doc, m_State));
            var doc = ContentLoader.Load(Json.Replace(@"""id"": ""slow"",", @"""id"": ""slow"", ""remind"": { ""after"": 20, ""do"": [ { ""do"": ""stopSay"" } ] },")).Document;
            var runner = new ScenarioRunner(doc, m_State);
            runner.GoToStep("slow");
            Assert.IsTrue(ContentPrompt.Waits(doc, m_State));
        }

        [Test]
        public void AnOpenQuizHidesTheHint()
        {
            Assert.AreEqual("h.ask", Hint());
            m_Runner.LineEnded("ari", "L1");
            m_Runner.LineEnded("ari", "L2");
            Assert.IsNull(Hint());
        }

        [Test]
        public void AStepAboutToLeaveDoesNotFlashItsHint()
        {
            m_Runner.GoToStep("fast");
            Hint();   // image d'avant le compte à rebours : elle ne compte pas comme montrée
            m_Runner.Tick();
            Assert.IsNotNull(m_State.Get(ContentKeys.AutoNext));
            Assert.IsNull(Hint());
        }

        [Test]
        public void ALongPauseShowsItsHintUntilTheEnd()
        {
            m_Runner.GoToStep("slow");
            m_Runner.Tick();
            Assert.AreEqual("h.slow", Hint());
            m_Now += 5000;
            Assert.AreEqual("h.slow", Hint("h.slow"));
        }

        [Test]
        public void SkippingTwiceAtOnceSkipsOneLine()
        {
            Assert.IsTrue(ContentGestures.TryDecode(ContentGestures.Skip("ari", "L1"), out var kind, out var guide, out var line));
            Assert.AreEqual(ContentGestures.KindSkip, kind);
            m_Runner.LineEnded(guide, line);
            m_Runner.LineEnded(guide, line);
            Assert.AreEqual("L2", m_State.Get(ContentKeys.Line));
        }
    }
}
