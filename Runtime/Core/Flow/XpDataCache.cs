using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Evaveo.MRKit.Flow
{
    /// <summary>
    /// Copie locale des fichiers de la bibliothèque (manifeste, catalogues, vignettes), multi-support étape 5
    /// (2026-12-09). Casque et PC : fichiers sous <c>persistentDataPath</c>, la bibliothèque marche hors ligne. Web :
    /// pas de fichiers synchrones (IndexedDB), copie en mémoire le temps de la page et catalogues lus par URL.
    /// </summary>
    public interface IXpDataCache
    {
        /// <summary>Les catalogues peuvent être relus depuis le disque (sinon : par URL, en ligne seulement).</summary>
        bool LocalFiles { get; }

        void Write(string relativePath, byte[] bytes);

        /// <summary>null si absent.</summary>
        byte[] Read(string relativePath);

        /// <summary>Chemin disque de <paramref name="relativePath"/> ; null sans fichiers locaux.</summary>
        string PathOf(string relativePath);
    }

    /// <summary>Fichiers sous <c>persistentDataPath/XpData/&lt;plateforme&gt;</c>.</summary>
    public sealed class FileXpDataCache : IXpDataCache
    {
        readonly string m_Root;

        public FileXpDataCache(string root) => m_Root = root;

        public bool LocalFiles => true;

        public void Write(string relativePath, byte[] bytes)
        {
            var path = PathOf(relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, bytes);
        }

        public byte[] Read(string relativePath)
        {
            var path = PathOf(relativePath);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public string PathOf(string relativePath) => Path.Combine(m_Root, relativePath);
    }

    /// <summary>En mémoire, le temps de la session (web).</summary>
    public sealed class MemoryXpDataCache : IXpDataCache
    {
        readonly Dictionary<string, byte[]> m_Files = new();

        public bool LocalFiles => false;

        public void Write(string relativePath, byte[] bytes) => m_Files[relativePath] = bytes;

        public byte[] Read(string relativePath) => m_Files.TryGetValue(relativePath, out var b) ? b : null;

        public string PathOf(string relativePath) => null;
    }

    public static class XpDataCaches
    {
        /// <summary>Cache du support courant : mémoire dans le navigateur, fichiers ailleurs.</summary>
        public static IXpDataCache ForPlatform(string root) =>
            Application.platform == RuntimePlatform.WebGLPlayer ? new MemoryXpDataCache() : new FileXpDataCache(root);
    }
}
