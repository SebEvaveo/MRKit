using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Package.Tests
{
    public class PackageActionsTests
    {
        /// <summary>Faux git : rend la sortie préparée pour la première commande (git status) et enregistre tout.</summary>
        sealed class FakeGit : IGit
        {
            public readonly List<string> Calls = new();
            public string Status = "# branch.oid abc\n# branch.head main\n# branch.upstream origin/main\n# branch.ab +0 -0\n";
            public readonly Dictionary<string, GitResult> Results = new();

            public GitResult Run(params string[] args)
            {
                var line = string.Join(" ", args);
                Calls.Add(line);
                if (args[0] == "status") return new GitResult(0, Status, "", false);
                return Results.TryGetValue(args[0], out var r) ? r : new GitResult(0, "", "", false);
            }
        }

        const string NoUpstream = "# branch.oid abc\n# branch.head main\n";

        [Test] public void Pull_Refused_WhenDirty()
        {
            var git = new FakeGit(); git.Status += "1 .M N... 100644 100644 100644 a a f.cs\n";
            StringAssert.StartsWith("ERREUR", PackageActions.Pull(git));
            Assert.IsFalse(git.Calls.Any(c => c.StartsWith("pull")));
        }

        [Test] public void Pull_Refused_WhenDiverged()
        {
            var git = new FakeGit(); git.Status = git.Status.Replace("+0 -0", "+1 -2");
            StringAssert.StartsWith("ERREUR", PackageActions.Pull(git));
        }

        [Test] public void Pull_RunsFfOnly()
        {
            var git = new FakeGit(); git.Status = git.Status.Replace("+0 -0", "+0 -2");
            StringAssert.StartsWith("OK", PackageActions.Pull(git));
            Assert.Contains("pull --ff-only", git.Calls);
        }

        [Test] public void CommitAndPush_Refused_WhenMessageEmpty() =>
            StringAssert.StartsWith("ERREUR", PackageActions.CommitAndPush(new FakeGit(), "  "));

        [Test] public void CommitAndPush_Refused_WhenBehind()
        {
            var git = new FakeGit(); git.Status = git.Status.Replace("+0 -0", "+0 -1");
            StringAssert.StartsWith("ERREUR", PackageActions.CommitAndPush(git, "msg"));
        }

        [Test] public void CommitAndPush_NoUpstream_CommitsWithoutPush()
        {
            var git = new FakeGit { Status = NoUpstream + "? new.cs\n" };
            var result = PackageActions.CommitAndPush(git, "msg");
            StringAssert.Contains("pas de dépôt distant", result);
            Assert.Contains("add -A", git.Calls);
            Assert.Contains("commit -m msg", git.Calls);
            Assert.IsFalse(git.Calls.Any(c => c.StartsWith("push")));
        }

        [Test] public void Tag_Refused_WhenNotSemVer() =>
            StringAssert.StartsWith("ERREUR", PackageActions.Tag(new FakeGit(), "1.0", "1.0.0"));

        [Test] public void Tag_Refused_WhenVersionMismatch() =>
            StringAssert.StartsWith("ERREUR", PackageActions.Tag(new FakeGit(), "v9.9.9", "0.1.0"));

        [Test] public void Tag_Refused_WhenDirty()
        {
            var git = new FakeGit(); git.Status += "? x\n";
            StringAssert.StartsWith("ERREUR", PackageActions.Tag(git, "v0.1.0", "0.1.0"));
        }

        [Test] public void Status_FetchesOnlyWithUpstream()
        {
            var tracked = new FakeGit();
            PackageActions.Status(tracked, fetch: true);
            Assert.Contains("fetch --quiet", tracked.Calls);
            var local = new FakeGit { Status = NoUpstream };
            PackageActions.Status(local, fetch: true);
            Assert.IsFalse(local.Calls.Any(c => c.StartsWith("fetch")));
        }

        [Test] public void ShouldWarn_FalseInBatchMode() =>
            Assert.IsFalse(PackageStartupCheck.ShouldWarn(true, false, true, CloneState.Behind));

        [Test] public void ShouldWarn_OncePerSession()
        {
            Assert.IsTrue(PackageStartupCheck.ShouldWarn(false, false, true, CloneState.Behind));
            Assert.IsFalse(PackageStartupCheck.ShouldWarn(false, true, true, CloneState.Behind));
        }

        [Test] public void ShouldWarn_OnlyBehindOrDiverged()
        {
            Assert.IsTrue(PackageStartupCheck.ShouldWarn(false, false, true, CloneState.Diverged));
            Assert.IsFalse(PackageStartupCheck.ShouldWarn(false, false, true, CloneState.Unpushed));
            Assert.IsFalse(PackageStartupCheck.ShouldWarn(false, false, false, CloneState.Behind));
        }

        [Test] public void Run_TimesOut_ReturnsError()
        {
            var watch = Stopwatch.StartNew();
            var r = new GitProcess(".", 1, "powershell").Run("-NoProfile", "-Command", "Start-Sleep 5");
            Assert.IsTrue(r.TimedOut);
            Assert.Less(watch.Elapsed.TotalSeconds, 3.5);
        }

        [Test] public void Run_MissingExecutable_ReturnsMinusOne() =>
            Assert.AreEqual(-1, new GitProcess(".", 5, "git-introuvable-xyz").Run("status").ExitCode);
    }
}
