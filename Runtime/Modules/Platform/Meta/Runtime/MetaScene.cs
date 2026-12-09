using UnityEngine;
using UnityEngine.XR.ARFoundation;
#if UNITY_ANDROID || UNITY_EDITOR
using UnityEngine.XR.OpenXR.Features.Meta;
#endif

namespace Evaveo.MRKit.Platform.Meta
{
    /// <summary>
    /// Scan de pièce Meta (« Space Setup ») : l'autorisation USE_SCENE, sans laquelle aucun plan ni boîte ne remonte
    /// (échec silencieux), et le lancement du scan.
    /// </summary>
    public static class MetaScene
    {
        public const string ScenePermission = "com.oculus.permission.USE_SCENE";

        /// <summary>Lance le Space Setup de Meta ; faux sans session Meta OpenXR (Editor, navigateur) ou si refusé.</summary>
        public static bool TryRequestSceneCapture()
        {
#if !(UNITY_ANDROID || UNITY_EDITOR)
            return false;
#else
            var session = Object.FindAnyObjectByType<ARSession>();
            return session != null && session.subsystem is MetaOpenXRSessionSubsystem meta && meta.TryRequestSceneCapture();
#endif
        }
    }
}
