using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// XP publiées embarquées dans l'APK unique (variante du Hub, <c>XpBuild.BuildHubWith</c>) : jouables dès
    /// l'installation, sans téléchargement ni réseau. Les bundles sont dans <c>StreamingAssets/MRKitXpData</c>, l'index
    /// et les catalogues dans <c>Resources</c>. Les adresses du serveur de données sont redirigées vers ces fichiers ;
    /// leurs noms portent une empreinte : une publication plus récente a d'autres noms et se télécharge normalement.
    /// </summary>
    public static class XpDataEmbedded
    {
        /// <summary>Ressource texte : index des XP embarquées (<see cref="Index"/>, JSON).</summary>
        public const string IndexResource = "MRKitEmbeddedXps";

        /// <summary>Dossier des bundles dans StreamingAssets : <c>&lt;Folder&gt;/&lt;plateforme&gt;/&lt;Id&gt;/…</c>.</summary>
        public const string Folder = "MRKitXpData";

        [Serializable]
        public sealed class Index
        {
            /// <summary>Entrées du manifeste au moment du build.</summary>
            public List<XpDataEntry> xps = new();
            /// <summary>Bundles embarqués, relatifs au dossier de la plateforme (« Glade/xxx.bundle »).</summary>
            public List<string> files = new();
        }

        static Index s_Index;
        static HashSet<string> s_Files;
        static Func<IResourceLocation, string> s_Previous;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            s_Index = null;
            s_Files = null;
            s_Previous = null;
        }

        /// <summary>XP embarquées, liste vide dans un Hub ordinaire.</summary>
        public static IReadOnlyList<XpDataEntry> Entries => Load().xps;

        static Index Load()
        {
            if (s_Index != null) return s_Index;
            var text = Resources.Load<TextAsset>(IndexResource);
            s_Index = (text != null ? JsonUtility.FromJson<Index>(text.text) : null) ?? new Index();
            s_Files = new HashSet<string>(s_Index.files, StringComparer.Ordinal);
            return s_Index;
        }

        /// <summary>Redirige les bundles embarqués ; sans effet dans un Hub ordinaire. À appeler avant tout chargement.</summary>
        public static void Install()
        {
            if (Load().files.Count == 0 || Addressables.InternalIdTransformFunc == Redirect) return;
            s_Previous = Addressables.InternalIdTransformFunc;
            Addressables.InternalIdTransformFunc = Redirect;
        }

        static string Redirect(IResourceLocation location)
        {
            var id = s_Previous != null ? s_Previous(location) : location.InternalId;
            return LocalPath(id, $"{XpData.BaseUrl}/{XpData.Platform}/", s_Files, $"{Application.streamingAssetsPath}/{Folder}/{XpData.Platform}/");
        }

        /// <summary><paramref name="address"/>, ou le chemin embarqué si ce fichier du serveur est dans l'APK.</summary>
        public static string LocalPath(string address, string serverRoot, ICollection<string> files, string localRoot)
        {
            if (address == null || files == null || !address.StartsWith(serverRoot, StringComparison.Ordinal)) return address;
            var file = address.Substring(serverRoot.Length);
            return files.Contains(file) ? localRoot + file : address;
        }

        /// <summary>Vrai si <paramref name="entry"/> est exactement une publication embarquée.</summary>
        public static bool Contains(XpDataEntry entry) => entry != null && Entries.Any(e => Same(e, entry));

        public static XpDataEntry Find(string id) => Entries.FirstOrDefault(e => e.id == id);

        static bool Same(XpDataEntry a, XpDataEntry b) => a.id == b.id && a.version == b.version && a.published == b.published;

        /// <summary>Catalogue Addressables embarqué de <paramref name="id"/>, null si absent.</summary>
        public static byte[] Catalog(string id) => Bytes($"{IndexResource}/{id}_catalog");

        /// <summary>Vignette embarquée de <paramref name="id"/>, null si absente.</summary>
        public static byte[] Thumbnail(string id) => Bytes($"{IndexResource}/{id}_thumbnail");

        static byte[] Bytes(string resource)
        {
            var asset = Resources.Load<TextAsset>(resource);
            return asset != null ? asset.bytes : null;
        }

        /// <summary>
        /// Manifeste à montrer : celui du serveur (ou sa dernière copie), complété par les XP embarquées. L'embarquée gagne
        /// si l'XP manque au manifeste, si elle y est plus ancienne, ou si la publiée demande un Hub plus récent.
        /// </summary>
        public static XpDataManifest Merge(XpDataManifest manifest, IReadOnlyList<XpDataEntry> embedded, Func<XpDataEntry, bool> compatible)
        {
            if (embedded == null || embedded.Count == 0) return manifest;
            manifest ??= new XpDataManifest();
            foreach (var mine in embedded)
            {
                var i = manifest.xps.FindIndex(x => x != null && x.id == mine.id);
                if (i < 0) manifest.xps.Add(mine);
                else if (Newer(mine, manifest.xps[i]) || !compatible(manifest.xps[i])) manifest.xps[i] = mine;
            }
            return manifest;
        }

        static bool Newer(XpDataEntry a, XpDataEntry b) =>
            a.version != b.version ? a.version > b.version : string.CompareOrdinal(a.published ?? "", b.published ?? "") > 0;
    }
}
