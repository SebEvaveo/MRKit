using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Page « Casques » (ex-onglet Build ; livraison, supports et builds PC / web : page Livraison) : autour des boutons
    /// de build APK de la fenêtre, les options (IL2CPP rapide, scripts seuls, VR), ce qu'il faut savoir avant de builder
    /// (dernier APK, durée du dernier build, cache des shaders), les vérifications avant build (une bloquante grise les
    /// boutons, sauf « Builder quand même ») et l'historique des builds de l'XP.
    /// </summary>
    public sealed class BuildTab : IXpTab, IXpSectionHost
    {
        VisualElement m_Sections;

        public string Tab => XpToolSections.Build;

        public VisualElement SectionHost => m_Sections;

        static readonly string[] k_BuildButtons = { "btn-build", "btn-build-run", "btn-apk" };

        VisualElement m_Root;
        Label m_Info;
        VisualElement m_Checks;
        VisualElement m_History;
        Toggle m_Force;
        Toggle m_ScriptsOnly;
        ExperienceDefinition m_Xp;
        Action<string> m_Say;


        public void Build(VisualElement root, Action<string> say)
        {
            m_Root = root;
            var extra = root.Q("build-extra");

            m_Info = new Label { name = "build-more" };
            m_Info.AddToClassList("xp-build-info");
            extra.Add(m_Info);
            var options = new VisualElement();
            options.AddToClassList("xp-row");
            m_ScriptsOnly = new Toggle("Scripts only") { value = XpBuildOptions.ScriptsOnly, tooltip = "Ne recompile que le code : seulement si le dernier build réussi avait les mêmes réglages." };
            m_ScriptsOnly.RegisterValueChangedCallback(e => XpBuildOptions.ScriptsOnly = e.newValue);
            var fast = new Toggle("IL2CPP rapide (build de test)") { value = XpBuildOptions.FastIl2cpp, tooltip = "« Faster (smaller) builds » le temps du build ; « Faster runtime » pour un build de livraison." };
            fast.RegisterValueChangedCallback(e => { XpBuildOptions.FastIl2cpp = e.newValue; Show(m_Xp); });
            options.Add(m_ScriptsOnly);
            options.Add(fast);
            extra.Add(options);

            // Full VR: a second APK (VRShell + the XP's scene), never the same as the MR one.
            var vr = new VisualElement();
            vr.AddToClassList("xp-row");
            var vrToggle = new Toggle("VR complète (APK « -VR »)") { value = XpBuildOptions.Vr, tooltip = "Les boutons Build / Build & Run / APK produisent l'APK VR : pièce virtuelle (fiche, sinon celle du Kit), pas de passthrough ni de scan, téléportation. Décoché : réalité mixte." };
            vrToggle.RegisterValueChangedCallback(e => { XpBuildOptions.Vr = e.newValue; Show(m_Xp); });
            var vrPlay = new Button(() =>
            {
                if (m_Xp != null) say(XpBuild.PlayVr(m_Xp.Id));
            }) { text = "Tester VR dans l'Editor", tooltip = "Shell VR + scène de l'XP en Play (XR actif : simulation ou Link)." };
            vr.Add(vrToggle);
            vr.Add(vrPlay);
            extra.Add(vr);


            m_Say = say;
            m_Sections = new VisualElement { name = "build-sections" };
            extra.Add(m_Sections);   // Sections des modules (build sur le serveur…), IXpToolSection.Tab = "build".

            var after = root.Q("build-after");
            after.Add(Title("Vérifications avant build"));
            m_Checks = new VisualElement();
            after.Add(m_Checks);
            m_Force = new Toggle("Builder quand même") { tooltip = "Passer outre une vérification bloquante." };
            m_Force.RegisterValueChangedCallback(_ => Show(m_Xp));
            after.Add(m_Force);
            after.Add(new Button(() => Show(m_Xp)) { text = "Revérifier" });
            after.Add(Title("Historique des builds"));
            m_History = new VisualElement();
            after.Add(m_History);
        }

        public void Show(ExperienceDefinition xp)
        {
            m_Xp = xp;
            if (m_Root == null)
                return;
            m_Checks.Clear();
            m_History.Clear();
            if (xp == null)
            {
                m_Info.text = "";
                return;
            }

            var history = BuildHistory.Load(xp.Id);
            var last = history.LastOrDefault();
            var apk = XpBuild.LastApk(xp.Id);
            var apkInfo = string.IsNullOrEmpty(apk) ? "aucun" : $"{Path.GetFileName(apk)} — {Mb(new FileInfo(apk).Length)}, {File.GetLastWriteTime(apk):yyyy-MM-dd HH:mm}";
            m_Info.text = $"Dernier APK : {apkInfo}"
                          + $"\nDernier build : {(last == null ? "aucun enregistré" : $"{last.Date}, {Duration(last.Seconds)}, {(last.Success ? "réussi" : "raté")}")}"
                          + $"\nCache des shaders : {Mb(FolderBytes("Library/ShaderCache"))} (le vider rallonge le build suivant)";
            m_ScriptsOnly.SetEnabled(BuildRecord.ScriptsOnlyAllowed(history, XpBuildOptions.FastIl2cpp, false, XpBuildOptions.Vr)
                                     || BuildRecord.ScriptsOnlyAllowed(history, XpBuildOptions.FastIl2cpp, true, XpBuildOptions.Vr));

            var checks = BuildChecks.Run(xp);
            foreach (var c in checks)
            {
                var line = new Label($"{Mark(c.Level)} {c.Label} : {c.Detail}");
                line.AddToClassList("xp-check");
                line.AddToClassList(c.Level switch { CheckLevel.Block => "xp-check-block", CheckLevel.Warn => "xp-check-warn", _ => "xp-check-ok" });
                m_Checks.Add(line);
            }
            var blocked = checks.Any(c => c.Level == CheckLevel.Block) && !m_Force.value;
            var window = m_Root.panel?.visualTree ?? m_Root;
            foreach (var name in k_BuildButtons)
                window.Q<Button>(name)?.SetEnabled(!blocked);

            for (var i = history.Count - 1; i >= 0 && i >= history.Count - 10; i--)
            {
                var r = history[i];
                var perf = r.Perf != null && r.Perf.Lines > 0 ? $" — casque : {r.Perf.FpsAvg:0} i/s (min {r.Perf.FpsMin:0}), GPU {r.Perf.GpuPct:0} %" : "";
                var flags = (r.ScriptsOnly ? " scripts" : "") + (r.FastIl2cpp ? " il2cpp-rapide" : "") + (r.Development ? " dev" : "");
                m_History.Add(new Label($"{(r.Success ? "✔" : "✘")} {r.Date}  v{r.Version}  {Duration(r.Seconds)}  {Mb(r.ApkBytes)}{flags}{perf}"));
            }
            if (history.Count == 0)
                m_History.Add(new Label("Aucun build enregistré (l'historique commence au prochain build)."));
        }

        static string Rel(string path)
        {
            var root = Directory.GetCurrentDirectory();
            return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length).TrimStart('\\', '/') : path;
        }

        static Label Title(string text)
        {
            var l = new Label(text);
            l.AddToClassList("xp-title");
            l.style.marginTop = 8;
            return l;
        }

        static string Mark(CheckLevel level) => level switch { CheckLevel.Block => "✘", CheckLevel.Warn => "⚠", _ => "✔" };

        static string Mb(long bytes) => $"{bytes / 1048576.0:0} Mo";

        static string Duration(double seconds) =>
            seconds >= 3600 ? $"{(int)(seconds / 3600)} h {(int)(seconds % 3600 / 60):00}" : seconds >= 60 ? $"{(int)(seconds / 60)} min {(int)(seconds % 60):00}" : $"{seconds:0} s";

        // Walking Library/ShaderCache costs ~0,1 s to minutes as it grows: read at most once a minute.
        static long s_FolderBytes;
        static double s_FolderBytesAt = -100;

        static long FolderBytes(string path)
        {
            if (UnityEditor.EditorApplication.timeSinceStartup - s_FolderBytesAt < 60)
                return s_FolderBytes;
            s_FolderBytesAt = UnityEditor.EditorApplication.timeSinceStartup;
            try
            {
                return s_FolderBytes = Directory.Exists(path) ? new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
