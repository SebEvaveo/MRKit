using System.Linq;
using Evaveo.MRKit.Editor;
using NUnit.Framework;

namespace Evaveo.MRKit.EvaboxBridge.Tests
{
    public class EvaboxToolsTests
    {
        [Test]
        public void MinimalFolders_KeepsEachFolderOnce_AndDropsSubfolders()
        {
            var kept = EvaboxTools.MinimalFolders(new[] { "Assets/A/B", "Assets/A", "Assets/AB", "Assets/A", "Assets/C/D", "" });
            CollectionAssert.AreEquivalent(new[] { "Assets/A", "Assets/AB", "Assets/C/D" }, kept);
        }

        [Test]
        public void ReadWriteState_RoundTripsTheGuids()
        {
            var state = EvaboxTools.ReadWriteState(new[] { "aa", "bb" }, true);
            Assert.AreEqual("aa=1;bb=1", state);
            Assert.AreEqual("aa=0;bb=0", EvaboxTools.ReadWriteState(new[] { "aa", "bb" }, false));
            CollectionAssert.AreEqual(new[] { "aa", "bb" }, EvaboxTools.GuidsOf(state));
            Assert.IsEmpty(EvaboxTools.GuidsOf(""));
        }

        [Test]
        public void IsMergeFolder_RefusesAnythingButAnEvaboxMergeFolder()
        {
            Assert.IsFalse(EvaboxTools.IsMergeFolder("Packages/com.evaveo.mrkit"));
            Assert.IsFalse(EvaboxTools.IsMergeFolder(""));
            Assert.IsFalse(EvaboxTools.IsMergeFolder("Assets/Nope/MaterialMerge/Missing"));
        }

        [Test]
        public void JournalHandler_IsFoundForEvaboxActionsOnly()
        {
            Assert.IsInstanceOf<EvaboxJournalHandler>(XpJournalHandlers.For(EvaboxTools.MergeAction));
            Assert.IsInstanceOf<EvaboxJournalHandler>(XpJournalHandlers.For(EvaboxTools.ReadWriteAction));
            Assert.IsNull(XpJournalHandlers.For(OptimiseActions.CapTexturesAction));
        }

        [Test]
        public void Sections_AreFoundForBothTabs()
        {
            var sections = XpToolSections.All();
            Assert.IsTrue(sections.Any(s => s is EvaboxOptimisationSection && s.Tab == XpToolSections.Optimisation));
            Assert.IsTrue(sections.Any(s => s is EvaboxLightingSection && s.Tab == XpToolSections.Lighting));
        }
    }
}
