using System.IO;
using System.Linq;
using Evaveo.MRKit.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Evaveo.MRKit.Editor
{
    /// <summary>
    /// Branche le point d'entrée générique du Kit (<see cref="XpContent"/>) sur l'<see cref="XpBootstrap"/> d'une scène
    /// (<c>m_Content</c>) : une XP créée n'a aucun code propre. Ses parties (Plateau3DContent, DataXpContent…) se posent
    /// sur le même objet ou dans le plateau.
    /// </summary>
    static class XpContentWiring
    {
        internal static string Wire(string id, string scenePath)
        {
            if (!File.Exists(scenePath))
                return $"OK câblage de {id} ignoré : scène {scenePath} absente.";
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                var bootstrap = scene.GetRootGameObjects()
                    .SelectMany(go => go.GetComponentsInChildren<XpBootstrap>(true))
                    .FirstOrDefault();
                if (bootstrap == null) return $"ERREUR aucun XpBootstrap dans {scenePath}.";
                var so = new SerializedObject(bootstrap);
                var prop = so.FindProperty("m_Content");
                if (prop.objectReferenceValue == null)
                {
                    prop.objectReferenceValue = bootstrap.GetComponent<XpContent>() ?? bootstrap.gameObject.AddComponent<XpContent>();
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                return EditorSceneManager.SaveScene(scene)
                    ? $"OK XpContent branché sur l'XpBootstrap de {scenePath}."
                    : $"ERREUR enregistrement de {scenePath} impossible.";
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
