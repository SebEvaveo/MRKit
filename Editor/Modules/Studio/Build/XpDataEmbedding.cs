using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Evaveo.MRKit.Flow;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// XP publiées mises dans l'APK unique le temps de son build (<see cref="XpBuild.BuildHubWith"/>) : manifeste,
    /// catalogues et bundles pris sur le serveur de données, posés dans StreamingAssets et Resources, retirés à la fin.
    /// Lecture : <see cref="XpDataEmbedded"/>.
    /// </summary>
    public static class XpDataEmbedding
    {
        const string k_Target = "Assets/StreamingAssets/" + XpDataEmbedded.Folder;
        const string k_Download = "Library/MRKitXpData";

        /// <summary>XP demandées pour le build en cours ; null = Hub ordinaire.</summary>
        public static string[] Requested;

        /// <summary>D'où prendre les XP demandées ; null = serveur de données de la fiche.</summary>
        public static string Source;

        /// <summary>Télécharge et contrôle les XP demandées ; index vide sans demande. Lève une exception si l'une manque.</summary>
        public static XpDataEmbedded.Index Fetch(string dataUrl)
        {
            var index = new XpDataEmbedded.Index();
            if (Requested == null || Requested.Length == 0) return index;
            var platform = EditorUserBuildSettings.activeBuildTarget.ToString();
            var root = $"{(Source ?? dataUrl).Trim().TrimEnd('/')}/{platform}";
            if (Directory.Exists(k_Download)) Directory.Delete(k_Download, true);
            using var web = new WebClient();
            var manifest = JsonUtility.FromJson<XpDataManifest>(Encoding.UTF8.GetString(web.DownloadData($"{root}/{XpData.ManifestFile}")));
            var layouts = XpData.ParseLayouts(TypeLayouts.ForProject());
            foreach (var id in Requested)
            {
                var entry = manifest.xps.FirstOrDefault(x => x.id == id && !string.IsNullOrEmpty(x.catalog))
                            ?? throw new InvalidOperationException($"{id} n'est pas publiée sur {root} : la publier d'abord.");
                if (XpData.Missing(entry, layouts) is { Count: > 0 } missing)
                    throw new InvalidOperationException($"{id} d{entry.version} ne marche pas avec ce code ({string.Join(", ", missing.Take(5))}) : la republier.");
                Directory.CreateDirectory($"{k_Download}/{platform}/{id}");
                var catalog = web.DownloadData($"{root}/{entry.catalog}");
                File.WriteAllBytes($"{k_Download}/{id}_catalog.bytes", catalog);
                if (!string.IsNullOrEmpty(entry.thumbnail)) web.DownloadFile($"{root}/{entry.thumbnail}", $"{k_Download}/{id}_thumbnail.bytes");
                long total = 0;
                foreach (var bundle in BundlesOf(catalog))
                {
                    var file = $"{k_Download}/{platform}/{id}/{bundle}";
                    web.DownloadFile($"{root}/{id}/{bundle}", file);
                    total += new FileInfo(file).Length;
                    index.files.Add($"{id}/{bundle}");
                }
                if (total != entry.size)
                    throw new InvalidOperationException($"{id} d{entry.version} incomplète : {total} octets reçus, {entry.size} publiés.");
                index.xps.Add(entry);
            }
            return index;
        }

        /// <summary>
        /// Bundles nommés dans un catalogue Addressables (« nom_empreinte.bundle »). Lus dans le binaire : Addressables ne
        /// donne pas de lecture publique hors chargement ; la taille totale est contrôlée contre le manifeste.
        /// </summary>
        public static List<string> BundlesOf(byte[] catalog) =>
            Regex.Matches(Encoding.GetEncoding("ISO-8859-1").GetString(catalog), @"[A-Za-z0-9][\w.\-]*_[0-9a-f]{32}\.bundle")
                .Select(m => m.Value).Distinct().OrderBy(b => b, StringComparer.Ordinal).ToList();

        /// <summary>Pose les fichiers téléchargés dans le projet (<paramref name="resources"/> : dossier Resources du build).</summary>
        public static void Write(XpDataEmbedded.Index index, string resources)
        {
            if (index.xps.Count == 0) return;
            File.WriteAllText($"{resources}/{XpDataEmbedded.IndexResource}.json", JsonUtility.ToJson(index), new UTF8Encoding(false));
            Directory.CreateDirectory($"{resources}/{XpDataEmbedded.IndexResource}");
            foreach (var file in Directory.GetFiles(k_Download, "*.bytes"))
                File.Move(file, $"{resources}/{XpDataEmbedded.IndexResource}/{Path.GetFileName(file)}");
            Directory.CreateDirectory(k_Target);
            foreach (var dir in Directory.GetDirectories(k_Download)) Directory.Move(dir, $"{k_Target}/{Path.GetFileName(dir)}");
            Directory.Delete(k_Download, true);
        }

        /// <summary>Retire ce qu'un build a posé dans StreamingAssets (aussi après un build interrompu).</summary>
        public static void Clear()
        {
            if (AssetDatabase.IsValidFolder(k_Target)) AssetDatabase.DeleteAsset(k_Target);
            if (!Directory.Exists(k_Target)) return;
            Directory.Delete(k_Target, true);
            if (File.Exists(k_Target + ".meta")) File.Delete(k_Target + ".meta");
        }

        [InitializeOnLoadMethod]
        static void ClearAfterCrash() => EditorApplication.delayCall += () => { if (!BuildPipeline.isBuildingPlayer && !EditorApplication.isPlayingOrWillChangePlaymode) Clear(); };
    }
}
