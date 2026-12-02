using System.Text.RegularExpressions;

namespace Evaveo.MRKit.Editor.Package
{
    /// <summary>Actions du clone Git du paquet. Retours « OK … » / « ERREUR … », jamais d'exception.</summary>
    public static class PackageActions
    {
        static readonly Regex k_Tag = new(@"^v\d+\.\d+\.\d+$");

        public static CloneStatus Status(IGit git, bool fetch)
        {
            var status = Read(git);
            if (fetch && status.HasUpstream)
            {
                git.Run("fetch", "--quiet");
                status = Read(git);
            }
            return status;
        }

        static CloneStatus Read(IGit git)
        {
            var r = git.Run("status", "--porcelain=v2", "--branch");
            return r.Ok ? GitStatusParser.Parse(r.Output) : GitStatusParser.Parse(null);
        }

        static string Report(GitResult r, string ok) =>
            r.Ok ? "OK " + ok : "ERREUR " + (string.IsNullOrWhiteSpace(r.Error) ? r.Output : r.Error).Trim();

        public static string Pull(IGit git)
        {
            var s = Read(git);
            if (s.State == CloneState.NotAClone) return "ERREUR le paquet n'est pas un clone Git";
            if (s.Dirty) return "ERREUR modifications locales : commiter avant de tirer";
            if (s.State == CloneState.Diverged) return "ERREUR historique divergent : à résoudre à la main";
            if (!s.HasUpstream) return "ERREUR pas de dépôt distant";
            return Report(git.Run("pull", "--ff-only"), "tiré");
        }

        public static string CommitAndPush(IGit git, string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return "ERREUR message de commit vide";
            var s = Read(git);
            if (s.State == CloneState.NotAClone) return "ERREUR le paquet n'est pas un clone Git";
            if (s.State == CloneState.Behind || s.State == CloneState.Diverged) return "ERREUR en retard sur le dépôt : tirer d'abord";
            if (s.Dirty)
            {
                var add = git.Run("add", "-A");
                if (!add.Ok) return Report(add, "");
                var commit = git.Run("commit", "-m", message.Trim());
                if (!commit.Ok) return Report(commit, "");
            }
            if (!s.HasUpstream) return "OK commité localement (pas de dépôt distant)";
            return Report(git.Run("push"), "commité et poussé");
        }

        public static string Tag(IGit git, string tag, string packageVersion)
        {
            if (tag == null || !k_Tag.IsMatch(tag)) return "ERREUR tag attendu de la forme v1.2.3";
            if (tag != "v" + packageVersion) return $"ERREUR le tag {tag} ne correspond pas à la version du package.json ({packageVersion})";
            var s = Read(git);
            if (s.State == CloneState.NotAClone) return "ERREUR le paquet n'est pas un clone Git";
            if (s.Dirty) return "ERREUR modifications locales : commiter avant de taguer";
            var existing = git.Run("tag", "--list", tag);
            if (existing.Ok && existing.Output.Trim() == tag) return $"ERREUR le tag {tag} existe déjà";
            var created = git.Run("tag", "-a", tag, "-m", tag);
            if (!created.Ok) return Report(created, "");
            if (!s.HasUpstream) return $"OK tag {tag} posé localement (pas de dépôt distant)";
            return Report(git.Run("push", "origin", tag), $"tag {tag} posé et poussé");
        }
    }
}
