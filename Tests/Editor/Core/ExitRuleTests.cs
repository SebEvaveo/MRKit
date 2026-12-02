using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Core.Tests
{
    public class ExitRuleTests
    {
        static ExitRule Rule(string step, params string[] exits) => new ExitRule { StepId = step, ExitIds = exits };

        [Test]
        public void ToPolicy_KeepsDeclaredOrder()
        {
            var policy = ExitRule.ToPolicy(new[] { Rule("coloc", "solo", "retry") });
            CollectionAssert.AreEqual(new[] { "solo", "retry" }, policy.AllowedFor("coloc"));
        }

        [Test]
        public void ToPolicy_IgnoresEmptyRule()
        {
            var policy = ExitRule.ToPolicy(new[] { Rule("coloc"), Rule("", "solo"), null });
            CollectionAssert.IsEmpty(policy.AllowedFor("coloc"));
            CollectionAssert.IsEmpty(policy.AllowedFor(""));
        }

        [Test]
        public void Unknown_ReportsExitNotDeclared()
        {
            var steps = new IStartupStep[] { new FakeStep("table", StartupPhase.Space, "retry", "front") };
            var errors = ExitRule.Unknown(new[] { Rule("table", "frnot", "front") }, steps);
            Assert.AreEqual(1, errors.Count);
            StringAssert.StartsWith("ERREUR", errors[0]);
            StringAssert.Contains("table.frnot", errors[0]);
        }

        [Test]
        public void Unknown_ReportsMissingStep()
        {
            var steps = new IStartupStep[] { new FakeStep("table", StartupPhase.Space, "retry") };
            var errors = ExitRule.Unknown(new[] { Rule("coloc", "solo") }, steps);
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains("coloc", errors[0]);
            StringAssert.Contains("étape absente", errors[0]);
        }

        [Test]
        public void Unknown_Empty_WhenAllDeclared()
        {
            var steps = new IStartupStep[] { new FakeStep("table", StartupPhase.Space, "retry", "front") };
            CollectionAssert.IsEmpty(ExitRule.Unknown(new[] { Rule("table", "front") }, steps));
        }
    }
}
