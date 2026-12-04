using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Content.Tests
{
    public class StateTargetTests
    {
        [Test]
        public void Apply_ShowsAndHides_AndUndoesTheOtherValue()
        {
            var root = new GameObject("roof");
            var roof = new GameObject("Toit");
            var inside = new GameObject("Intérieur");
            try
            {
                inside.SetActive(false);
                var target = root.AddComponent<StateTarget>();
                target.SetLooksForTest(new[]
                {
                    new StateTarget.Look { Value = "closed" },
                    new StateTarget.Look { Value = "open", Hide = new[] { roof }, Show = new[] { inside } },
                });
                target.Apply("open");
                Assert.IsFalse(roof.activeSelf);
                Assert.IsTrue(inside.activeSelf);
                target.Apply("closed");
                Assert.IsTrue(roof.activeSelf, "ce que « open » avait caché revient");
                Assert.IsFalse(inside.activeSelf);
                Assert.AreEqual("closed", target.Current);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(roof);
                Object.DestroyImmediate(inside);
            }
        }
    }
}

namespace Evaveo.MRKit.Content.Tests
{
    public class ContentCardTests
    {
        [NUnit.Framework.Test]
        public void Cards_OpenClose_AndResetTourRestartsSequence()
        {
            var r = ContentLoader.Load(@"{ ""schemaVersion"": 1, ""board"": ""B"", ""entities"": [
                { ""id"": ""welcome"", ""anchor"": ""."", ""card"": { ""title"": ""t"", ""buttons"": [""dismiss""], ""local"": true } },
                { ""id"": ""a"", ""poi"": {} } ],
              ""scenario"": { ""start"": [ { ""do"": ""openCard"", ""entity"": ""welcome"" } ],
                ""steps"": [ { ""id"": ""a"", ""entity"": ""a"" } ],
                ""rules"": [ { ""on"": ""stepEnter"", ""step"": ""*"", ""do"": [ { ""do"": ""closeCard"" } ] },
                             { ""on"": ""button"", ""id"": ""restart"", ""do"": [ { ""do"": ""resetTour"" }, { ""do"": ""openCard"", ""entity"": ""welcome"" } ] } ] } }");
            NUnit.Framework.Assert.IsTrue(r.Ok, string.Join("\n", r.Problems));
            var state = new MemoryContentState();
            var runner = new ScenarioRunner(r.Document, state);
            runner.Begin();
            NUnit.Framework.Assert.AreEqual("welcome", state.Get(ContentKeys.Card));
            NUnit.Framework.Assert.IsTrue(CardSpec.Read(r.Document.Find("welcome")).Local);
            runner.GoToStep("a");
            NUnit.Framework.Assert.IsNull(state.Get(ContentKeys.Card));
            NUnit.Framework.Assert.AreEqual("a", state.Get(ContentKeys.LastStep));
            runner.Button("restart");
            NUnit.Framework.Assert.IsNull(state.Get(ContentKeys.Step));
            NUnit.Framework.Assert.IsNull(state.Get(ContentKeys.LastStep));
            NUnit.Framework.Assert.AreEqual("welcome", state.Get(ContentKeys.Card));
        }
    }
}
