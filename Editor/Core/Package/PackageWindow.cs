using System.IO;
using System.Threading.Tasks;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor.Package
{
    /// <summary>
    /// Vérifie au démarrage (hors batchmode, une fois par session, hors du thread principal) si le clone embarqué du
    /// paquet est en retard sur son dépôt ; si oui, ouvre la fenêtre Paquet avec un bandeau. Jamais de log ni de dialogue.
    /// </summary>
    [InitializeOnLoad]
    public static class PackageStartupCheck
    {
        const string k_SessionKey = "Evaveo.MRKit.PackageStartupCheck";

        public static bool ShouldWarn(bool batchMode, bool alreadyCheckedThisSession, bool embeddedClone, CloneState state) =>
            !batchMode && !alreadyCheckedThisSession && embeddedClone &&
            (state == CloneState.Behind || state == CloneState.Diverged);

        static PackageStartupCheck()
        {
            if (Application.isBatchMode || SessionState.GetBool(k_SessionKey, false))
                return;
            SessionState.SetBool(k_SessionKey, true);
            if (!PackageWindow.IsEmbeddedClone())
                return;
            var git = PackageWindow.CreateGit(30);
            Task.Run(() => PackageActions.Status(git, fetch: true)).ContinueWith(t =>
            {
                if (t.Status != TaskStatus.RanToCompletion) return;
                var state = t.Result.State;
                EditorApplication.delayCall += () =>
                {
                    if (ShouldWarn(Application.isBatchMode, false, true, state))
                        PackageWindow.Open(banner: "Le paquet MR Kit est en retard sur son dépôt : tirer avant de travailler.");
                };
            });
        }
    }

    /// <summary>Fenêtre MRKit/Paquet : état du clone Git du paquet, tirer, commit + pousser, taguer.</summary>
    public sealed class PackageWindow : EditorWindow
    {
        [SerializeField] int m_GitTimeoutSeconds = 30;
        [SerializeField] string m_Banner;
        [SerializeField] string m_LastResult;
        CloneStatus m_Status;

        public static string PackageDir => Path.GetFullPath(MRKitPaths.Root);
        public static bool IsEmbeddedClone() => Directory.Exists(Path.Combine(PackageDir, ".git"));
        public static IGit CreateGit(int timeoutSeconds) => new GitProcess(PackageDir, timeoutSeconds);

        [MenuItem("MRKit/Paquet")]
        static void Menu() => Open(null);

        public static void Open(string banner)
        {
            var window = GetWindow<PackageWindow>("Paquet MR Kit");
            window.m_Banner = banner;
            window.Refresh(false);
        }

        static string PackageVersion()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(MRKitPaths.Root + "/package.json");
            return info?.version ?? "?";
        }

        static string Label(CloneState state) => state switch
        {
            CloneState.NotAClone => "Pas un clone Git (mode consommation)",
            CloneState.NoUpstream => "Sans dépôt distant",
            CloneState.UpToDate => "À jour",
            CloneState.Behind => "En retard : tirer",
            CloneState.Unpushed => "Modifs non poussées",
            CloneState.Diverged => "Divergé : à résoudre",
            _ => "Conflit",
        };

        void Refresh(bool fetch)
        {
            m_Status = IsEmbeddedClone() ? PackageActions.Status(CreateGit(m_GitTimeoutSeconds), fetch) : GitStatusParser.Parse(null);
            Build();
        }

        void Act(System.Func<IGit, string> action)
        {
            m_LastResult = action(CreateGit(m_GitTimeoutSeconds));
            Refresh(false);
        }

        void CreateGUI() => Build();

        void Build()
        {
            var root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = root.style.paddingRight = root.style.paddingTop = 8;
            if (!string.IsNullOrEmpty(m_Banner))
                root.Add(new HelpBox(m_Banner, HelpBoxMessageType.Warning));
            var embedded = IsEmbeddedClone();
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(MRKitPaths.Root + "/package.json");
            root.Add(new Label($"Mode : {(embedded ? "Édition (clone embarqué)" : "Consommation")}" +
                               (embedded ? "" : $" — {info?.packageId}")));
            root.Add(new Label($"Version du package.json : {PackageVersion()}"));
            if (embedded)
            {
                root.Add(new Label($"Branche : {m_Status.Branch}{(m_Status.Detached ? " (détachée)" : "")}" +
                                   (m_Status.HasUpstream ? $" → {m_Status.Upstream}" : "")));
                root.Add(new Label($"État : {Label(m_Status.State)}  (+{m_Status.Ahead} / -{m_Status.Behind}, " +
                                   $"{m_Status.Changed} modifiés, {m_Status.Untracked} nouveaux, {m_Status.Conflicts} conflits)"));
            }
            root.Add(new Button(() => Refresh(true)) { text = "Actualiser" });
            var pull = new Button(() => Act(PackageActions.Pull)) { text = "Tirer" };
            pull.SetEnabled(embedded && m_Status.HasUpstream && !m_Status.Dirty && m_Status.State != CloneState.Diverged);
            root.Add(pull);
            var message = new TextField("Message de commit");
            root.Add(message);
            var commit = new Button(() => Act(g => PackageActions.CommitAndPush(g, message.value))) { text = "Commit + pousser" };
            commit.SetEnabled(embedded && m_Status.State != CloneState.Behind && m_Status.State != CloneState.Diverged);
            root.Add(commit);
            var tag = new TextField("Tag") { value = "v" + PackageVersion() };
            root.Add(tag);
            var tagButton = new Button(() => Act(g => PackageActions.Tag(g, tag.value, PackageVersion()))) { text = "Taguer" };
            tagButton.SetEnabled(embedded && !m_Status.Dirty);
            root.Add(tagButton);
            var foldout = new Foldout { text = "Nouveau module…", value = false };
            var moduleId = new TextField("Id (ex. Foo.Bar)");
            var category = new PopupField<string>("Catégorie",
                new System.Collections.Generic.List<string> { "Plateforme", "Espace", "Multijoueur", "Interaction", "Contenu", "Médias", "Rendu", "Outils" }, 4);
            var package = new TextField("Paquet requis (facultatif, nom@version)");
            foldout.Add(moduleId); foldout.Add(category); foldout.Add(package);
            var create = new Button(() =>
            {
                m_LastResult = Evaveo.MRKit.Editor.Modules.ModuleScaffoldWriter.Create(moduleId.value, category.value,
                    string.IsNullOrWhiteSpace(package.value) ? null : package.value);
                Build();
            }) { text = "Créer le module" };
            create.SetEnabled(embedded);
            foldout.Add(create);
            root.Add(foldout);
            if (!string.IsNullOrEmpty(m_LastResult))
                root.Add(new HelpBox(m_LastResult, m_LastResult.StartsWith("OK") ? HelpBoxMessageType.Info : HelpBoxMessageType.Error));
        }
    }
}
