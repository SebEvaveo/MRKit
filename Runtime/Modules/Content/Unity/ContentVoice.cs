using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Voix d'un média ou d'une carte dans la langue courante : l'adresse <c>VO_SC01</c> devient
    /// <c>VO_SC01_&lt;langue&gt;</c> si ce clip existe dans Addressables (une piste par langue, rangée par l'import du
    /// storyboard), sinon reste <c>VO_SC01</c> (voix unique, toutes langues).
    /// </summary>
    public static class ContentVoice
    {
        public static string Localized(string voice, string language) =>
            string.IsNullOrEmpty(voice) || string.IsNullOrEmpty(language) ? null : voice + "_" + language;

        /// <summary>Rend l'adresse à charger (asynchrone : la recherche passe par le catalogue Addressables).</summary>
        public static void Resolve(string voice, Action<string> then)
        {
            var key = Localized(voice, TextSources.Language);
            if (key == null) { then(voice); return; }
            AsyncOperationHandle<IList<IResourceLocation>> h;
            try { h = Addressables.LoadResourceLocationsAsync(key, typeof(AudioClip)); }
            catch (Exception) { then(voice); return; }
            h.Completed += op =>
            {
                var found = op.Status == AsyncOperationStatus.Succeeded && op.Result != null && op.Result.Count > 0;
                Addressables.Release(op);
                then(found ? key : voice);
            };
        }
    }
}
