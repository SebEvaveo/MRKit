using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    public class ContentSpecsTests
    {
        const string Json = @"{ ""schemaVersion"": 1, ""board"": ""B"", ""tags"": [""sites"", ""eau""],
          ""entities"": [
            { ""id"": ""a"", ""tags"": [""sites""], ""poi"": { ""label"": ""k.a"", ""visible"": ""sequence"", ""hideWhenOpen"": true, ""offset"": [0, 0.036, 0] },
              ""panel"": { ""title"": ""k.a.t"", ""body"": ""k.a.b"", ""figures"": [ { ""value"": 13, ""label"": ""k.f"" } ],
                           ""noteTitle"": ""k.nt"", ""note"": ""k.n"", ""buttons"": [""play"", ""quiz"", ""close""] },
              ""media"": { ""clip"": ""a.mp4"" },
              ""quiz"": { ""question"": ""k.q"", ""answers"": [""k.q1"", ""k.q2"", ""k.q3""], ""right"": 1, ""explanation"": ""k.e"" },
              ""children"": [ { ""id"": ""a360"", ""poi"": { ""visible"": { ""focus"": ""a"" } } } ] },
            { ""id"": ""b"", ""tags"": [""eau""], ""poi"": { ""visible"": ""sequence"" } },
            { ""id"": ""c"", ""poi"": { ""visible"": ""sequence"" } },
            { ""id"": ""d"", ""poi"": {} },
            { ""id"": ""v"", ""media"": { ""kind"": ""audio"", ""clip"": ""VO_SC01"" } }
          ],
          ""scenario"": { ""steps"": [ { ""id"": ""a"", ""entity"": ""a"" }, { ""id"": ""b"", ""entity"": ""b"" }, { ""id"": ""c"", ""entity"": ""c"" } ] } }";

        ContentDocument m_Doc;
        MemoryContentState m_State;

        [SetUp]
        public void SetUp()
        {
            var r = ContentLoader.Load(Json);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            m_Doc = r.Document;
            m_State = new MemoryContentState();
        }

        bool Visible(string id, bool canAct = true) =>
            PoiVisibility.IsVisible(m_Doc, m_Doc.Find(id), PoiSpec.Read(m_Doc.Find(id)), m_State, canAct, "presenter");

        [Test]
        public void Specs_AreRead()
        {
            var poi = PoiSpec.Read(m_Doc.Find("a"));
            Assert.AreEqual("k.a", poi.Label);
            Assert.AreEqual(0.036f, poi.Offset[1], 1e-6f);
            Assert.IsTrue(poi.HideWhenOpen);
            var panel = PanelSpec.Read(m_Doc.Find("a"));
            Assert.AreEqual("13", panel.Figures[0].Value);
            Assert.AreEqual("a", panel.Media, "média par défaut : l'entité elle-même");
            CollectionAssert.AreEqual(new[] { "play", "quiz", "close" }, panel.Buttons);
            var quiz = QuizSpec.Read(m_Doc.Find("a"));
            Assert.IsTrue(quiz.IsRight(1));
            Assert.IsNull(quiz.Problem());
            Assert.IsNull(PanelSpec.Read(m_Doc.Find("b")));
            Assert.IsNull(FocusSpec.Read(m_Doc.Find("b")));
        }

        [Test]
        public void Sequence_FirstOnly_ThenNeighboursOfLastOpened()
        {
            Assert.IsTrue(Visible("a"));
            Assert.IsFalse(Visible("b"));
            Assert.IsFalse(Visible("c"));
            Assert.IsTrue(Visible("d"), "hors visite : toujours");
            m_State.Set(ContentKeys.LastStep, "c");
            Assert.IsFalse(Visible("a"));
            Assert.IsTrue(Visible("b"));
            Assert.IsTrue(Visible("c"));
        }

        [Test]
        public void HiddenWhenPanelOpen_ForGuests_ByFilter_AndByCondition()
        {
            m_State.Set(ContentKeys.Panel, "a");
            Assert.IsFalse(Visible("a"), "fiche ouverte");
            Assert.IsTrue(Visible("d"));
            Assert.IsFalse(Visible("d", canAct: false), "invité en Présentation");
            m_State.Set(ContentKeys.Panel, null);
            m_State.Set(ContentKeys.Filter, "eau");
            Assert.IsFalse(Visible("a"), "hors du thème");
            m_State.Set(ContentKeys.Filter, null);
            Assert.IsFalse(Visible("a360"));
            m_State.Set(ContentKeys.Focus, "a");
            Assert.IsTrue(Visible("a360"), "visible zoomé sur sa zone");
        }

        [Test]
        public void Forced_ShowHide_Wins()
        {
            m_State.Set(ContentKeys.Visible("b"), "1");
            Assert.IsTrue(Visible("b"));
            m_State.Set(ContentKeys.Visible("a"), "0");
            Assert.IsFalse(Visible("a"));
        }

        [Test]
        public void BadQuiz_IsAProblem()
        {
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1, ""board"": ""B"", ""entities"": [
                { ""id"": ""q"", ""quiz"": { ""question"": ""k"", ""answers"": [""x"", ""y""], ""right"": 5 } } ] }");
            StringAssert.Contains("hors des réponses", string.Join("\n", r.Problems));
        }

        [Test]
        public void AudioMedia_ClipIsAVoice()
        {
            var m = MediaSpec.Read(m_Doc.Find("v"));
            Assert.AreEqual("VO_SC01", m.Voice);
            Assert.IsNull(m.Clip);
            Assert.AreEqual("a.mp4", MediaSpec.Read(m_Doc.Find("a")).Clip);
        }
    }
}

namespace Evaveo.MRKit.Content.Tests
{
    public class ContentMediaTests
    {
        [Test]
        public void TogglePlay_PausesAndResumes_AtSamePosition_AndNegationPicksOneRule()
        {
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1, ""board"": ""B"", ""entities"": [ { ""id"": ""a"", ""media"": {} } ],
              ""scenario"": { ""rules"": [
                { ""on"": ""button"", ""id"": ""play"", ""do"": [ { ""do"": ""togglePlay"", ""entity"": ""a"" } ] },
                { ""on"": ""button"", ""id"": ""q"", ""if"": { ""quiz"": """" }, ""do"": [ { ""do"": ""openQuiz"", ""entity"": ""a"" } ] },
                { ""on"": ""button"", ""id"": ""q"", ""if"": { ""quiz"": ""!"" }, ""do"": [ { ""do"": ""closeQuiz"" } ] } ] } }");
            Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            long now = 1000;
            var state = new MemoryContentState(() => now);
            var runner = new ScenarioRunner(r.Document, state);
            runner.Button("play");
            Assert.AreEqual("1", state.Get(ContentKeys.Playing));
            now = 4000;
            runner.Button("play");
            Assert.AreEqual("0", state.Get(ContentKeys.Playing));
            Assert.AreEqual("3000", state.Get(ContentKeys.MediaPos));
            now = 10000;
            runner.Button("play");
            Assert.AreEqual("1", state.Get(ContentKeys.Playing));
            Assert.AreEqual("7000", state.Get(ContentKeys.MediaStart), "reprise : toujours 3 s après le début");
            runner.Button("q");
            Assert.AreEqual("a", state.Get(ContentKeys.Quiz), "une seule règle choisie au déclencheur");
            runner.Button("q");
            Assert.IsNull(state.Get(ContentKeys.Quiz));
        }

        [Test]
        public void Elapsed_FollowsSharedClock_AndPausePosition()
        {
            long now = 10000;
            var state = new MemoryContentState(() => now);
            state.Set(ContentKeys.MediaStart, "4000");
            state.Set(ContentKeys.Playing, "1");
            Assert.AreEqual(6.0, MediaSpec.Elapsed(state), 1e-9);
            state.Set(ContentKeys.Playing, "0");
            state.Set(ContentKeys.MediaPos, "2500");
            Assert.AreEqual(2.5, MediaSpec.Elapsed(state), 1e-9);
            Assert.IsTrue(MediaSpec.IsAddress("01_Dechargement"));
            Assert.IsFalse(MediaSpec.IsAddress("Experis/pole1.mp4"));
        }
    }
}
