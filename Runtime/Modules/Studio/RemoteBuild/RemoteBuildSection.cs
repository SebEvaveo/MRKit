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
    /// Section « Build sur le serveur » de l'onglet Build, apportée par le module Studio.RemoteBuild : lance un build
    /// sur le PC de build (depuis Plastic), suit sa progression, télécharge / installe l'APK. Réglages (adresse, jeton,
    /// projet) par poste, dans les EditorPrefs.
    /// </summary>
    public sealed class RemoteBuildSection : IXpToolSection
    {
        public const string ModuleId = "Studio.RemoteBuild";

        ExperienceDefinition m_Xp;
        Action<string> m_Say;
        // Build sur le serveur de build distant (RemoteBuild)
        VisualElement m_Remote, m_RemoteSettings, m_RemoteResults;
        Label m_RemoteInfo, m_RemoteStatus;
        ProgressBar m_RemoteBar;
        Button m_RemoteMr, m_RemoteVr, m_RemoteWeb, m_RemoteDownload, m_RemoteInstall, m_RemotePlay, m_RemoteLog, m_RemoteCancel;

        public string Tab => XpToolSections.Build;
        public string Title => "Build sur le serveur";
        public int Order => 0;

        public void Build(VisualElement root, Action<string> say)
        {
            m_Say = say;
            root.Add(BuildRemote());
            RemoteBuild.Changed += RefreshRemote;
        }

        public void Show(ExperienceDefinition xp)
        {
            m_Xp = xp;
            if (m_Remote == null) return;
            var on = xp == null || xp.Modules.Any(m => m != null && m.Enabled && m.ModuleId == ModuleId);
            var section = m_Remote.parent ?? m_Remote;
            section.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) return;
            RemoteBuild.RefreshPlastic();
            RefreshRemote();
        }

        // ------------------------------------------------------------------ build sur le serveur

        VisualElement BuildRemote()
        {
            m_Remote = new VisualElement { name = "remote-build" };
            m_RemoteInfo = new Label();
            m_RemoteInfo.AddToClassList("xp-build-info");
            m_Remote.Add(m_RemoteInfo);

            var row = new VisualElement();
            row.AddToClassList("xp-row");
            m_RemoteMr = new Button(() => StartRemote(RemoteBuildMode.Mr))
                { text = "APK MR sur le serveur", tooltip = "Réalité mixte, sur le PC de build. Ton éditeur reste libre pendant ce temps." };
            m_RemoteVr = new Button(() => StartRemote(RemoteBuildMode.Vr))
                { text = "APK VR sur le serveur", tooltip = "VR complète (BuildVr), avec un identifiant « .vr » : s'installe à côté de la MR sans la remplacer." };
            m_RemoteWeb = new Button(() => StartRemote(RemoteBuildMode.WebGL))
                { text = "WebGL sur le serveur", tooltip = "Variante navigateur, publiée par le serveur (lien à partager)." };
            var settings = new Button(() => m_RemoteSettings.style.display =
                m_RemoteSettings.style.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None) { text = "Réglages…" };
            row.Add(m_RemoteMr);
            row.Add(m_RemoteVr);
            row.Add(m_RemoteWeb);
            row.Add(settings);
            m_Remote.Add(row);

            m_RemoteSettings = RemoteSettings();
            m_RemoteSettings.style.display = DisplayStyle.None;
            m_Remote.Add(m_RemoteSettings);

            m_RemoteStatus = new Label();
            m_RemoteStatus.AddToClassList("xp-build-info");
            m_Remote.Add(m_RemoteStatus);
            m_RemoteBar = new ProgressBar { lowValue = 0, highValue = 100 };
            m_Remote.Add(m_RemoteBar);

            m_RemoteResults = new VisualElement();
            m_RemoteResults.AddToClassList("xp-row");
            m_RemoteDownload = new Button(() => WithBuild(t => RemoteBuild.Download(t, m_Say, false))) { text = "Télécharger l'APK" };
            m_RemoteInstall = new Button(() => WithBuild(t => RemoteBuild.Install(t, m_Say)))
                { text = "Installer sur mon casque", tooltip = "Télécharge l'APK si besoin, l'installe sur les casques cochés de CE poste et lance l'app." };
            m_RemotePlay = new Button(() => WithBuild(t => Application.OpenURL(t.State.playUrl))) { text = "Ouvrir la page WebGL" };
            m_RemoteLog = new Button(() => WithBuild(t => RemoteBuild.OpenLog(t, m_Say))) { text = "Voir le log" };
            m_RemoteCancel = new Button(() => WithBuild(t => RemoteBuild.Cancel(t, m_Say))) { text = "Annuler le build" };
            m_RemoteResults.Add(m_RemoteDownload);
            m_RemoteResults.Add(m_RemoteInstall);
            m_RemoteResults.Add(m_RemotePlay);
            m_RemoteResults.Add(m_RemoteLog);
            m_RemoteResults.Add(m_RemoteCancel);
            m_Remote.Add(m_RemoteResults);
            return m_Remote;
        }

        VisualElement RemoteSettings()
        {
            var box = new VisualElement();
            box.style.marginLeft = 8;
            var url = new TextField("Adresse du serveur") { value = RemoteBuild.ServerUrl, tooltip = "ex. http://serveur:port (ce poste doit être sur le même réseau ou tailnet)" };
            url.RegisterValueChangedCallback(e => { RemoteBuild.ServerUrl = e.newValue; RefreshRemote(); });
            var token = new TextField("Token") { value = RemoteBuild.Token, isPasswordField = true, tooltip = "Valeur \"token\" du config.json du PC de build." };
            token.RegisterValueChangedCallback(e => { RemoteBuild.Token = e.newValue; RefreshRemote(); });
            var project = new TextField("Projet sur le serveur") { value = RemoteBuild.ProjectId, tooltip = "Id du projet dans le catalogue du serveur (GET /api/catalog)." };
            project.RegisterValueChangedCallback(e => RemoteBuild.ProjectId = e.newValue);
            var test = new Button(() => RemoteBuild.TestConnection(m_Say)) { text = "Tester la connexion" };
            var note = new Label("Réglages propres à ce poste (préférences de l'éditeur), jamais archivés dans Plastic.");
            note.AddToClassList("xp-build-info");
            box.Add(url);
            box.Add(token);
            box.Add(project);
            box.Add(test);
            box.Add(note);
            return box;
        }

        void StartRemote(RemoteBuildMode mode)
        {
            if (m_Xp == null) return;
            if (string.IsNullOrEmpty(RemoteBuild.Token))
            {
                m_RemoteSettings.style.display = DisplayStyle.Flex;
                m_Say("ERREUR renseigne d'abord le token du serveur (Réglages).");
                return;
            }
            var p = RemoteBuild.Plastic;
            // Le serveur builde la dernière version ARCHIVÉE de la branche : prévenir si des modifications n'y sont pas.
            if (p != null && p.Pending.Length > 0 && !EditorUtility.DisplayDialog("Build sur le serveur",
                    $"{p.Pending.Length} fichier(s) modifié(s) sur ce poste ne sont pas archivés : ils ne seront PAS dans ce build.\n\n" +
                    $"Le serveur builde la branche {p.Branch ?? "par défaut"} telle qu'elle est dans Plastic.\n\n" +
                    string.Join("\n", p.Pending.Take(8).Select(f => "• " + Rel(f))) + (p.Pending.Length > 8 ? "\n…" : ""),
                    "Lancer quand même", "Annuler"))
                return;
            RemoteBuild.Start(m_Xp, mode, p?.Branch, m_Say);
        }

        void WithBuild(Action<RemoteBuild.Tracked> action)
        {
            var t = m_Xp != null ? RemoteBuild.Current(m_Xp.Id) : null;
            if (t?.State != null) action(t);
        }

        void RefreshRemote()
        {
            if (m_Remote == null) return;
            var p = RemoteBuild.Plastic;
            var lines = new List<string>
            {
                $"Serveur : {RemoteBuild.ServerUrl}" + (string.IsNullOrEmpty(RemoteBuild.Token) ? " — ⚠ token non renseigné (Réglages)" : ""),
                p == null ? "Branche Plastic : lecture…"
                : p.Error != null ? $"Branche Plastic : {p.Error} — le serveur prendra sa branche par défaut"
                : $"Branche buildée : {p.Branch} (dernière version archivée ; ce poste est sur cs:{p.Changeset})",
            };
            if (p != null && p.Pending.Length > 0)
                lines.Add($"⚠ {p.Pending.Length} fichier(s) modifié(s) non archivé(s), absent(s) du build : " +
                          string.Join(", ", p.Pending.Take(3).Select(Path.GetFileName)) + (p.Pending.Length > 3 ? "…" : ""));
            m_RemoteInfo.text = string.Join("\n", lines);

            var t = m_Xp != null ? RemoteBuild.Current(m_Xp.Id) : null;
            var s = t?.State;
            var running = s != null && !s.done;
            m_RemoteMr.SetEnabled(m_Xp != null && !running);
            m_RemoteVr.SetEnabled(m_Xp != null && !running);
            m_RemoteWeb.SetEnabled(m_Xp != null && !running);

            if (s == null)
            {
                m_RemoteStatus.text = m_Xp == null ? "" : "Aucun build serveur pour cette XP.";
                m_RemoteBar.style.display = DisplayStyle.None;
                m_RemoteResults.style.display = DisplayStyle.None;
                return;
            }

            var text = $"{RemoteBuild.ModeLabel(t.Mode)} {s.id} — {RemoteBuild.StatusLabel(s.status)}";
            if (s.status == "queued" && !string.IsNullOrEmpty(s.waitReason)) text += $"\n⏳ {s.waitReason}";
            if (s.status == "running") text += $"\n{s.step}{(string.IsNullOrEmpty(s.phase) ? "" : " › " + s.phase)}";
            if (s.done && !string.IsNullOrEmpty(s.result)) text += $"\n{s.result}";
            if (!string.IsNullOrEmpty(t.LocalFile)) text += $"\nAPK téléchargé : {Rel(t.LocalFile)}";
            if (!string.IsNullOrEmpty(t.Note)) text += $"\n⚠ {t.Note}";
            m_RemoteStatus.text = text;

            // Barre : téléchargement en cours, sinon progression estimée du build (moyenne des builds identiques).
            if (t.Download >= 0)
            {
                m_RemoteBar.style.display = DisplayStyle.Flex;
                m_RemoteBar.value = t.Download * 100;
                m_RemoteBar.title = $"Téléchargement {t.Download * 100:0} %";
            }
            else if (s.status == "running")
            {
                var elapsed = RemoteBuild.Elapsed(s);
                m_RemoteBar.style.display = DisplayStyle.Flex;
                if (s.expectedSeconds > 0)
                {
                    var left = s.expectedSeconds - elapsed;
                    m_RemoteBar.value = (float)Math.Min(99, elapsed / s.expectedSeconds * 100);
                    m_RemoteBar.title = left > 0 ? $"{m_RemoteBar.value:0} % — ≈ {Duration(left)} restantes" : "plus long que d'habitude…";
                }
                else
                {
                    m_RemoteBar.value = 0;
                    m_RemoteBar.title = $"{Duration(elapsed)} écoulées — premier build de ce type, pas d'estimation";
                }
            }
            else m_RemoteBar.style.display = DisplayStyle.None;

            var apk = s.success && t.Mode != RemoteBuildMode.WebGL && s.artifacts != null && s.artifacts.Length > 0;
            m_RemoteResults.style.display = DisplayStyle.Flex;
            m_RemoteDownload.style.display = apk ? DisplayStyle.Flex : DisplayStyle.None;
            m_RemoteInstall.style.display = apk ? DisplayStyle.Flex : DisplayStyle.None;
            m_RemoteDownload.SetEnabled(t.Download < 0);
            m_RemoteInstall.SetEnabled(t.Download < 0);
            m_RemotePlay.style.display = s.success && !string.IsNullOrEmpty(s.playUrl) ? DisplayStyle.Flex : DisplayStyle.None;
            m_RemoteCancel.style.display = running ? DisplayStyle.Flex : DisplayStyle.None;
        }

        static string Rel(string path)
        {
            var root = Directory.GetCurrentDirectory();
            return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length).TrimStart('\\', '/') : path;
        }

        static string Duration(double seconds) =>
            seconds >= 3600 ? $"{(int)(seconds / 3600)} h {(int)(seconds % 3600 / 60):00}" : seconds >= 60 ? $"{(int)(seconds / 60)} min {(int)(seconds % 60):00}" : $"{seconds:0} s";
    }
}
