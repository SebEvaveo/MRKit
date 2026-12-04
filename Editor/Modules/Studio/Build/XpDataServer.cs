using System.Diagnostics;
using System.IO;
using Evaveo.MRKit.Core;
using UnityEditor;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Serveur des XP publiées en données (<see cref="XpDataPublisher.OutputRoot"/>) pour la bibliothèque du Hub : lance
    /// <c>Tools~/Serve-XpData.ps1</c> du paquet dans une fenêtre PowerShell (adresse à mettre dans la fiche du Hub
    /// affichée, Ctrl+C ou fermer la fenêtre pour arrêter). CLI : <c>XpDataServer.Start()</c> / <c>Stop()</c> / <c>Status()</c>.
    /// </summary>
    public static class XpDataServer
    {
        const string k_PidKey = "Evaveo.MRKit.XpDataServer.Pid";
        public const int DefaultPort = 8091;

        static string Script => Path.GetFullPath(Path.Combine(MRKitPaths.Root, "Tools~", "Serve-XpData.ps1"));

        [MenuItem("MRKit/Données/Lancer le serveur des XP")]
        static void StartMenu() => UnityEngine.Debug.Log(Start());

        [MenuItem("MRKit/Données/Arrêter le serveur des XP")]
        static void StopMenu() => UnityEngine.Debug.Log(Stop());

        public static string Start(int port = DefaultPort)
        {
            if (Running(out var pid)) return $"OK serveur des XP déjà lancé (processus {pid}).";
            var root = Path.GetFullPath(XpDataPublisher.OutputRoot);
            if (!Directory.Exists(root)) return $"ERREUR rien de publié dans {root} : publier une XP d'abord.";
            if (!File.Exists(Script)) return $"ERREUR script absent : {Script}";
            var process = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoExit -ExecutionPolicy Bypass -File \"{Script}\" -Root \"{root}\" -Port {port}",
                UseShellExecute = true,
            });
            if (process == null) return "ERREUR PowerShell n'a pas démarré.";
            SessionState.SetInt(k_PidKey, process.Id);
            return $"OK serveur des XP lancé sur le port {port} (processus {process.Id}), dossier {root}.";
        }

        public static string Stop()
        {
            if (!Running(out var pid)) return "OK aucun serveur des XP lancé depuis cet Editor.";
            // La fenêtre PowerShell et le Python qu'elle a lancé : tout l'arbre.
            using (var kill = Process.Start(new ProcessStartInfo("taskkill", $"/PID {pid} /T /F") { UseShellExecute = false, CreateNoWindow = true }))
                kill?.WaitForExit(5000);
            SessionState.EraseInt(k_PidKey);
            return "OK serveur des XP arrêté.";
        }

        public static string Status() =>
            Running(out var pid) ? $"OK serveur des XP lancé (processus {pid})." : "OK serveur des XP arrêté.";

        static bool Running(out int pid)
        {
            pid = SessionState.GetInt(k_PidKey, 0);
            if (pid == 0) return false;
            try { return !Process.GetProcessById(pid).HasExited; }
            catch { return false; }
        }
    }
}
