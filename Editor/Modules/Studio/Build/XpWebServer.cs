using System;
using System.IO;
using System.Net;
using System.Threading;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Petit serveur HTTP local (localhost) qui sert le dernier build WebGL d'une XP, pour l'ouvrir dans le navigateur
    /// (un build WebGL ne marche pas en file://). Un seul à la fois ; s'arrête au rechargement des scripts.
    /// </summary>
    public static class XpWebServer
    {
        public const int DefaultPort = 8090;

        static HttpListener s_Listener;
        static string s_Root;

        public static bool Running => s_Listener != null && s_Listener.IsListening;
        public static string Url { get; private set; } = "";

        /// <summary>Sert le dernier build WebGL de l'XP et l'ouvre dans le navigateur.</summary>
        public static string Open(string id, int port = DefaultPort)
        {
            var folder = XpBuild.LastWebGL(id);
            if (string.IsNullOrEmpty(folder)) return $"ERREUR aucun build WebGL de {id} : builder d'abord.";
            Stop();
            try
            {
                s_Root = Path.GetFullPath(folder);
                s_Listener = new HttpListener();
                Url = $"http://localhost:{port}/";
                s_Listener.Prefixes.Add(Url);
                s_Listener.Start();
                var listener = s_Listener;
                new Thread(() => Serve(listener)) { IsBackground = true, Name = "XpWebServer" }.Start();
                Application.OpenURL(Url);
                return $"OK {Url} sert {folder}.";
            }
            catch (Exception e)
            {
                Stop();
                return $"ERREUR serveur web sur le port {port} : {e.Message}";
            }
        }

        public static string Stop()
        {
            if (s_Listener == null) return "OK aucun serveur web.";
            try { s_Listener.Close(); } catch (Exception) { }
            s_Listener = null;
            Url = "";
            return "OK serveur web arrêté.";
        }

        static void Serve(HttpListener listener)
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try { context = listener.GetContext(); }
                catch (Exception) { return; }
                ThreadPool.QueueUserWorkItem(_ => Answer(context));
            }
        }

        static void Answer(HttpListenerContext context)
        {
            var response = context.Response;
            try
            {
                var relative = Uri.UnescapeDataString(context.Request.Url.AbsolutePath).TrimStart('/');
                if (relative.Length == 0) relative = "index.html";
                var path = Path.GetFullPath(Path.Combine(s_Root, relative));
                if (!path.StartsWith(s_Root, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                {
                    response.StatusCode = 404;
                    return;
                }
                var name = path;
                if (name.EndsWith(".gz")) { response.AddHeader("Content-Encoding", "gzip"); name = name[..^3]; }
                else if (name.EndsWith(".br")) { response.AddHeader("Content-Encoding", "br"); name = name[..^3]; }
                response.ContentType = Path.GetExtension(name).ToLowerInvariant() switch
                {
                    ".html" => "text/html; charset=utf-8",
                    ".js" => "application/javascript",
                    ".wasm" => "application/wasm",
                    ".css" => "text/css",
                    ".png" => "image/png",
                    ".ico" => "image/x-icon",
                    ".json" => "application/json",
                    ".mp4" => "video/mp4",
                    _ => "application/octet-stream",
                };
                var bytes = File.ReadAllBytes(path);
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception)
            {
                response.StatusCode = 500;
            }
            finally
            {
                try { response.Close(); } catch (Exception) { }
            }
        }

        [UnityEditor.InitializeOnLoadMethod]
        static void StopOnReload() => UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += () => Stop();
    }
}
