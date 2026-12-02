using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Package.Tests
{
    public class GitStatusParserTests
    {
        const string Head = "# branch.oid 2ff2767a8ea92cfb07405f4b57ed865cfb4398cb\n# branch.head main\n";
        const string Tracked = Head + "# branch.upstream origin/main\n";

        [Test] public void Parse_Empty_IsNotAClone()
        {
            Assert.AreEqual(CloneState.NotAClone, GitStatusParser.Parse("").State);
            Assert.AreEqual(CloneState.NotAClone, GitStatusParser.Parse(null).State);
        }

        [Test] public void Parse_Clean_IsUpToDate()
        {
            var s = GitStatusParser.Parse(Tracked + "# branch.ab +0 -0\n");
            Assert.AreEqual(CloneState.UpToDate, s.State);
            Assert.AreEqual("main", s.Branch);
            Assert.AreEqual("origin/main", s.Upstream);
        }

        [Test] public void Parse_Initial_NoUpstream() =>
            Assert.AreEqual(CloneState.NoUpstream, GitStatusParser.Parse("# branch.oid (initial)\n# branch.head main\n").State);

        [Test] public void Parse_Detached_SetsDetached()
        {
            var s = GitStatusParser.Parse("# branch.oid 2ff2767a\n# branch.head (detached)\n");
            Assert.IsTrue(s.Detached);
            Assert.AreEqual(CloneState.NoUpstream, s.State);
        }

        [Test] public void Parse_NoUpstream_WithCommits() =>
            Assert.AreEqual(CloneState.NoUpstream, GitStatusParser.Parse(Head).State);

        [Test] public void Parse_Behind()
        {
            var s = GitStatusParser.Parse(Tracked + "# branch.ab +0 -3\n");
            Assert.AreEqual(CloneState.Behind, s.State);
            Assert.AreEqual(3, s.Behind);
        }

        [Test] public void Parse_AheadOnly_IsUnpushed()
        {
            var s = GitStatusParser.Parse(Tracked + "# branch.ab +2 -0\n");
            Assert.AreEqual(CloneState.Unpushed, s.State);
            Assert.AreEqual(2, s.Ahead);
        }

        [Test] public void Parse_ModifiedFile_IsUnpushed()
        {
            var s = GitStatusParser.Parse(Tracked + "# branch.ab +0 -0\n1 .M N... 100644 100644 100644 587be6b4 587be6b4 a\n");
            Assert.AreEqual(CloneState.Unpushed, s.State);
            Assert.AreEqual(1, s.Changed);
        }

        [Test] public void Parse_Untracked_IsUnpushed()
        {
            var s = GitStatusParser.Parse(Tracked + "# branch.ab +0 -0\n? b\n");
            Assert.AreEqual(CloneState.Unpushed, s.State);
            Assert.AreEqual(1, s.Untracked);
        }

        [Test] public void Parse_AheadAndBehind_IsDiverged() =>
            Assert.AreEqual(CloneState.Diverged, GitStatusParser.Parse(Tracked + "# branch.ab +2 -3\n").State);

        [Test] public void Parse_UnmergedEntry_IsConflict()
        {
            var s = GitStatusParser.Parse(Tracked + "# branch.ab +2 -3\nu UU N... 100644 100644 100644 100644 a1 b2 c3 a\n");
            Assert.AreEqual(CloneState.Conflict, s.State);
            Assert.AreEqual(1, s.Conflicts);
        }

        [Test] public void Parse_RenamedEntry_CountsOnce()
        {
            var s = GitStatusParser.Parse(Tracked + "# branch.ab +0 -0\n2 R. N... 100644 100644 100644 a1 a1 R100 new.cs\told.cs\n");
            Assert.AreEqual(1, s.Changed);
        }
    }
}
