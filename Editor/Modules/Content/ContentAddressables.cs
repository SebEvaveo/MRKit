using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Outil d'export des XP en données : inscrit un asset (vidéo, voix, image) dans un groupe Addressables et rend son
    /// adresse (nom du fichier sans extension, points remplacés : ni dossier ni extension, <see cref="MediaSpec.IsAddress"/>).
    /// Le groupe est créé s'il manque : local, **non compressé** (Android ne lit pas une vidéo dans un bundle compressé),
    /// un bundle par asset.
    /// </summary>
    public static class ContentAddressables
    {
        public static string Register(Object asset, string group)
        {
            if (asset == null) return null;
            var path = AssetDatabase.GetAssetPath(asset);
            var address = Path.GetFileNameWithoutExtension(path).Replace('.', '_');
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            if (settings == null) return address;
            var g = settings.FindGroup(group);
            if (g == null)
            {
                g = settings.CreateGroup(group, false, false, true, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
                var schema = g.GetSchema<BundledAssetGroupSchema>();
                schema.Compression = BundledAssetGroupSchema.BundleCompressionMode.Uncompressed;
                schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
            }
            var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), g, false, false);
            entry.address = address;
            settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryMoved, entry, true);
            return address;
        }
    }
}
