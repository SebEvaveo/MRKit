using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace Evaveo.MRKit.Editor.Package
{
    public enum CloneState { NotAClone, NoUpstream, UpToDate, Behind, Unpushed, Diverged, Conflict }

    /// <summary>État du clone Git du paquet, lu dans <c>git status --porcelain=v2 --branch</c>.</summary>
    public readonly struct CloneStatus
    {
        public readonly string Branch, Upstream;
        public readonly int Ahead, Behind, Changed, Untracked, Conflicts;
        public readonly bool Detached;
        public readonly CloneState State;

        public CloneStatus(string branch, string upstream, int ahead, int behind, int changed, int untracked, int conflicts,
            bool detached, CloneState state)
        {
            Branch = branch; Upstream = upstream; Ahead = ahead; Behind = behind; Changed = changed;
            Untracked = untracked; Conflicts = conflicts; Detached = detached; State = state;
        }

        public bool Dirty => Changed > 0 || Untracked > 0 || Conflicts > 0;
        public bool HasUpstream => !string.IsNullOrEmpty(Upstream);
    }

    public static class GitStatusParser
    {
        public static CloneStatus Parse(string porcelainV2Branch)
        {
            if (string.IsNullOrWhiteSpace(porcelainV2Branch))
                return new CloneStatus(null, null, 0, 0, 0, 0, 0, false, CloneState.NotAClone);
            string branch = null, upstream = null;
            int ahead = 0, behind = 0, changed = 0, untracked = 0, conflicts = 0;
            var detached = false;
            foreach (var raw in porcelainV2Branch.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.StartsWith("# branch.head "))
                {
                    branch = line.Substring(14);
                    detached = branch == "(detached)";
                }
                else if (line.StartsWith("# branch.upstream ")) upstream = line.Substring(18);
                else if (line.StartsWith("# branch.ab "))
                {
                    var parts = line.Substring(12).Split(' ');
                    if (parts.Length == 2)
                    {
                        int.TryParse(parts[0].TrimStart('+'), out ahead);
                        int.TryParse(parts[1].TrimStart('-'), out behind);
                    }
                }
                else if (line.StartsWith("1 ") || line.StartsWith("2 ")) changed++;
                else if (line.StartsWith("u ")) conflicts++;
                else if (line.StartsWith("? ")) untracked++;
            }
            CloneState state;
            if (conflicts > 0) state = CloneState.Conflict;
            else if (ahead > 0 && behind > 0) state = CloneState.Diverged;
            else if (behind > 0) state = CloneState.Behind;
            else if (ahead > 0 || changed > 0 || untracked > 0) state = CloneState.Unpushed;
            else if (upstream == null) state = CloneState.NoUpstream;
            else state = CloneState.UpToDate;
            return new CloneStatus(branch, upstream, ahead, behind, changed, untracked, conflicts, detached, state);
        }
    }

    public readonly struct GitResult
    {
        public readonly int ExitCode;
        public readonly string Output, Error;
        public readonly bool TimedOut;

        public GitResult(int exitCode, string output, string error, bool timedOut)
        {
            ExitCode = exitCode; Output = output; Error = error; TimedOut = timedOut;
        }

        public bool Ok => ExitCode == 0 && !TimedOut;
    }

    public interface IGit
    {
        GitResult Run(params string[] args);
    }

    /// <summary>
    /// Lance git en processus, sans jamais attendre de saisie (<c>GIT_TERMINAL_PROMPT=0</c>) ni dépasser le délai : un dépôt
    /// privé sans identifiants rend une erreur au lieu de bloquer l'Editor.
    /// </summary>
    public sealed class GitProcess : IGit
    {
        readonly string m_WorkDir, m_Executable;
        readonly int m_TimeoutSeconds;

        public GitProcess(string workDir, int timeoutSeconds, string executable = "git")
        {
            m_WorkDir = workDir; m_TimeoutSeconds = timeoutSeconds; m_Executable = executable;
        }

        public GitResult Run(params string[] args)
        {
            var info = new ProcessStartInfo(m_Executable)
            {
                WorkingDirectory = m_WorkDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var a in args) info.ArgumentList.Add(a);
            info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            Process process;
            try { process = Process.Start(info); }
            catch (Exception e) { return new GitResult(-1, "", $"{m_Executable} introuvable : {e.Message}", false); }
            if (process == null) return new GitResult(-1, "", $"{m_Executable} introuvable", false);
            using (process)
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(m_TimeoutSeconds * 1000))
                {
                    try { process.Kill(); } catch (InvalidOperationException) { }
                    return new GitResult(-1, "", $"git : délai de {m_TimeoutSeconds} s dépassé", true);
                }
                Task.WaitAll(new Task[] { output, error }, 2000);
                return new GitResult(process.ExitCode, output.IsCompleted ? output.Result : "", error.IsCompleted ? error.Result : "", false);
            }
        }
    }
}
