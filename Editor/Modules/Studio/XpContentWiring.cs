using System;
using System.IO;
using System.Linq;
using Evaveo.MRKit.Flow;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Finishes <see cref="XpCatalog.Create"/>: the generated <c>&lt;Id&gt;Content</c> script only exists once Unity has
    /// compiled the new assembly, so the component is added on the scene's <see cref="XpBootstrap"/> (and set as its
    /// <c>m_Content</c>) after the next script reload. The pending XPs survive the domain reload in <see cref="SessionState"/>.
    /// </summary>
    static class XpContentWiring
    {
        const string k_Key = "GodMode.XpCatalog.PendingContent";

        internal static void Schedule(string id, string scenePath)
        {
            var pending = SessionState.GetString(k_Key, "");
            SessionState.SetString(k_Key, pending + id + "|" + scenePath + "\n");
        }

        /// <summary>Retire <paramref name="id"/> des XP à câbler (contenu fourni autrement, ex. APK unique).</summary>
        internal static void Cancel(string id)
        {
            var pending = SessionState.GetString(k_Key, "");
            var kept = pending.Split('\n').Where(l => l.Contains('|') && l.Split('|')[0] != id);
            SessionState.SetString(k_Key, string.Concat(kept.Select(l => l + "\n")));
        }

        [DidReloadScripts]
        static void OnReload()
        {
            var pending = SessionState.GetString(k_Key, "");
            if (pending.Length == 0) return;
            SessionState.EraseString(k_Key);
            foreach (var line in pending.Split('\n').Where(l => l.Contains('|')))
            {
                var parts = line.Split('|');
                Debug.Log(Wire(parts[0], parts[1]));
            }
        }

        internal static string Wire(string id, string scenePath)
        {
            if (!File.Exists(scenePath))
                return $"OK câblage de {id} ignoré : scène {scenePath} absente.";
            var type = Type.GetType(XpCatalog.ContentTypeName(id));
            if (type == null)
                return $"ERREUR {id}Content introuvable après compilation : l'ajouter à la main sur l'XpBootstrap de {scenePath}.";

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                var bootstrap = scene.GetRootGameObjects()
                    .SelectMany(go => go.GetComponentsInChildren<XpBootstrap>(true))
                    .FirstOrDefault();
                if (bootstrap == null) return $"ERREUR aucun XpBootstrap dans {scenePath}.";
                var content = bootstrap.GetComponent(type) ?? bootstrap.gameObject.AddComponent(type);
                var so = new SerializedObject(bootstrap);
                so.FindProperty("m_Content").objectReferenceValue = content;
                so.ApplyModifiedPropertiesWithoutUndo();
                return EditorSceneManager.SaveScene(scene)
                    ? $"OK {id}Content branché sur l'XpBootstrap de {scenePath}."
                    : $"ERREUR enregistrement de {scenePath} impossible.";
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
