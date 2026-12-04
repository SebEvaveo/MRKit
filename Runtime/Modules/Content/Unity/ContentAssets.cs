using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Images du contenu (fiches, icônes) chargées par adresse Addressables, gardées tant que le contenu tourne,
    /// libérées à la fin. Une adresse absente est signalée une fois.
    /// </summary>
    public sealed class ContentAssets : IDisposable
    {
        readonly Dictionary<string, AsyncOperationHandle<Texture2D>> m_Handles = new Dictionary<string, AsyncOperationHandle<Texture2D>>();

        /// <summary>La texture si elle est déjà chargée ; sinon lance le chargement et rappelle <paramref name="loaded"/>.</summary>
        public Texture2D Texture(string address, Action loaded)
        {
            if (string.IsNullOrEmpty(address)) return null;
            if (m_Handles.TryGetValue(address, out var h))
                return h.IsValid() && h.IsDone && h.Status == AsyncOperationStatus.Succeeded ? h.Result : null;
            var handle = Addressables.LoadAssetAsync<Texture2D>(address);
            m_Handles[address] = handle;
            handle.Completed += r =>
            {
                if (r.Status == AsyncOperationStatus.Succeeded && r.Result != null) loaded?.Invoke();
                else MRKitLog.Warn($"Content : pas d'image Addressables « {address} ».");
            };
            return null;
        }

        public void Dispose()
        {
            foreach (var h in m_Handles.Values)
                if (h.IsValid()) Addressables.Release(h);
            m_Handles.Clear();
        }
    }
}
