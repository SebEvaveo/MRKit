using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Evaveo.MRKit.Desktop
{
    /// <summary>
    /// Entry of the desktop (WebGL) variant, alone in the Kit scene <c>DesktopShell.unity</c>: owns the mouse camera,
    /// the flat screen UI (<see cref="DesktopScreenUI"/>), then loads the XP's own scene on top (build index 1, set by
    /// <c>XpBuild.BuildWebGL</c>; in the Editor, the scene of the EditorPrefs key <see cref="EditorSceneKey"/>, set by
    /// « Tester dans l'Editor »). The XP scene is never copied: the headset build and the browser build run the same
    /// scene. Its XR rig is turned off as soon as it is loaded (no headset; its camera would draw over this one).
    /// </summary>
    public sealed class DesktopShell : MonoBehaviour
    {
        public const string EditorSceneKey = "GodMode.Desktop.Scene";

        [SerializeField, Tooltip("Turn off the XP scene's XR rig (XROrigin) once loaded.")]
        bool m_DisableXrRig = true;

        [SerializeField, Tooltip("Components (type names) turned off before the rig. AR Foundation's occlusion manager throws " +
                                 "when it is disabled without an XR subsystem while these still listen to it.")]
        string[] m_DisableFirst = { "ARShaderOcclusion", "ARCameraBackground" };

        [SerializeField, Tooltip("Keep the shell (camera, flat UI) across scene loads: the Hub loads each XP in place of its " +
                                 "own scene (LoadSceneMode.Single), which would otherwise unload the shell too.")]
        bool m_Persistent = true;

        void Awake()
        {
            DesktopMode.Forced = true;
            SceneManager.sceneLoaded += OnLoaded;
            if (m_Persistent && Application.isPlaying)
                foreach (var root in gameObject.scene.GetRootGameObjects())
                    DontDestroyOnLoad(root);
        }

        void OnDestroy() => SceneManager.sceneLoaded -= OnLoaded;

        IEnumerator Start()
        {
            AsyncOperation load = null;
#if UNITY_EDITOR
            var path = UnityEditor.EditorPrefs.GetString(EditorSceneKey, "");
            if (!string.IsNullOrEmpty(path))
                load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                    new LoadSceneParameters(LoadSceneMode.Additive));
#endif
            if (load == null)
            {
                if (SceneManager.sceneCountInBuildSettings < 2)
                {
                    Debug.LogError("DesktopShell: no XP scene to load (build index 1 is empty).", this);
                    yield break;
                }
                load = SceneManager.LoadSceneAsync(1, LoadSceneMode.Additive);
            }
            yield return load;
        }

        // Runs after the loaded scene's Awake / OnEnable, before its Start: the XP looks for a camera in Start.
        void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene == gameObject.scene)
                return;
            SceneManager.SetActiveScene(scene);   // Lighting, skybox and new objects belong to the XP's scene.
            if (!m_DisableXrRig)
                return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var b in root.GetComponentsInChildren<Behaviour>(true))
                    if (b != null && System.Array.IndexOf(m_DisableFirst, b.GetType().Name) >= 0)
                        b.enabled = false;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var origin in root.GetComponentsInChildren<XROrigin>(true))
                    origin.gameObject.SetActive(false);
        }
    }
}
