using System.IO;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Editor;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Lighting.Editor
{
    /// <summary>
    /// Éclairage du plateau d'une XP en ligne de commande (<c>XpExtensions.Bake(id)</c>) et pour l'onglet Éclairage :
    /// cuisson des lightmaps, lightmaps Android.
    /// </summary>
    public static class XpExtensions
    {
        static IXpEditorExtension For(string xpId) => XpEditorExtensions.For(xpId);

        static string BusyReason() => XpEditorExtensions.BusyReason();

        /// <summary>
        /// The prefab the kit bakes for this XP: the one chosen on the definition (Éclairage tab), else the extension's,
        /// else the definition's board. The definition comes first: a path written in an extension went stale when the
        /// board's plateau changed (Experis, 2026-11-09) and the tab gave no way out.
        /// </summary>
        public static string BakePrefabOf(string xpId)
        {
            var def = XpCatalog.Find(xpId);
            if (def != null && def.LightingRead().BakePrefab != null)
                return AssetDatabase.GetAssetPath(def.LightingRead().BakePrefab);
            var ext = For(xpId);
            if (ext != null && !string.IsNullOrEmpty(ext.BakePrefab))
                return ext.BakePrefab;
            return def != null && def.Board != null ? AssetDatabase.GetAssetPath(def.Board) : null;
        }

        /// <summary>Lightmap folder of this XP's bake.</summary>
        public static string BakeFolderOf(string xpId, string prefab)
        {
            var folder = For(xpId)?.BakeOutFolder;
            return !string.IsNullOrEmpty(folder)
                ? folder
                : Path.Combine(Path.GetDirectoryName(prefab)!, Path.GetFileNameWithoutExtension(prefab) + "_Lighting").Replace('\\', '/');
        }

        /// <summary>Bakes the XP's board lighting (<see cref="PrefabLightmapBaker"/>) with the XP's options.</summary>
        public static string Bake(string xpId)
        {
            var busy = BusyReason();
            if (busy != null)
                return busy;
            var prefab = BakePrefabOf(xpId);
            if (string.IsNullOrEmpty(prefab))
                return $"ERREUR XP « {xpId} » : aucun plateau à cuire";
            var ext = For(xpId);
            var def = XpCatalog.Find(xpId);
            var options = new PrefabLightmapBaker.Options
            {
                Include = ext != null ? ext.MayBake : null,
                Prepare = ext != null ? ext.PrepareBake : null,
                AndroidMaxSize = def != null ? def.LightingRead().LightmapMaxSizeAndroid : 0,
                AndroidFormat = def != null ? (TextureImporterFormat)def.LightingRead().LightmapCompressionAndroid : TextureImporterFormat.Automatic,
            };
            (ext as IXpBakeOptions)?.Configure(options);
            return PrefabLightmapBaker.Bake(prefab, BakeFolderOf(xpId, prefab), options);
        }

        /// <summary>The fiche's Android lightmap setting (size, compression) put on the lightmaps already baked.</summary>
        public static string ApplyLightmapsAndroid(string xpId)
        {
            var busy = BusyReason();
            if (busy != null)
                return busy;
            var def = XpCatalog.Find(xpId);
            var prefab = BakePrefabOf(xpId);
            if (def == null || string.IsNullOrEmpty(prefab))
                return $"ERREUR XP « {xpId} » : aucun plateau";
            return PrefabLightmapBaker.ApplyAndroid(prefab, BakeFolderOf(xpId, prefab), def.LightingRead().LightmapMaxSizeAndroid,
                (TextureImporterFormat)def.LightingRead().LightmapCompressionAndroid);
        }
    }
}

namespace Evaveo.MRKit.Editor
{
    /// <summary>Optional, on an <see cref="IXpEditorExtension"/>: the XP tunes its bake (resolution, filtering…).</summary>
    public interface IXpBakeOptions
    {
        void Configure(Evaveo.MRKit.Lighting.Editor.PrefabLightmapBaker.Options options);
    }
}
