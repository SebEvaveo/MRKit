using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Evaveo.MRKit.VR
{
    /// <summary>
    /// Entry of the full-VR build, alone in the Kit scene <c>VRShell.unity</c> (scene 0 of the VR APK only): turns
    /// <see cref="VrMode"/> on, then loads the XP's own scene on top (build index 1, set by <c>XpBuild.BuildVr</c>; in
    /// the Editor, the scene of the EditorPrefs key <see cref="EditorSceneKey"/>, set by « Tester VR »). The XP scene
    /// is never copied: the MR and VR builds run the same scene. Its rig is kept (it is XR) but what makes the mixed
    /// reality is turned off: passthrough camera background, occlusion. The camera clears to an opaque colour and the
    /// tracking origin is the floor, so the virtual room (spawned by <c>XpBootstrap</c>) stands on the real floor.
    /// </summary>
    public sealed class VrShell : MonoBehaviour
    {
        public const string EditorSceneKey = "GodMode.VR.Scene";

        [SerializeField, Tooltip("Fallback virtual room when the sheet has none (champ « Pièce VR ») ; empty in the Kit (no project art).")]
        GameObject m_DefaultRoom;

        [SerializeField, Tooltip("Components (type names) turned off in the XP's scene: passthrough and occlusion. " +
                                 "Order matters: the occlusion listeners before the managers they listen to.")]
        string[] m_DisableInXp = { "ARShaderOcclusion", "AROcclusionManager", "ARCameraBackground", "ARCameraManager" };

        [SerializeField, Tooltip("Colour the headset camera clears to (opaque) behind the virtual room.")]
        Color m_Background = new Color(0.55f, 0.65f, 0.75f, 1f);

        [SerializeField, Tooltip("Track from the floor, so the room's floor (y = 0) is the real floor.")]
        bool m_FloorOrigin = true;

        [SerializeField, Tooltip("Runtime without floor tracking (Editor, some Link setups): eye height above the room's " +
                                 "floor, in metres, used as the rig's camera offset instead.")]
        float m_FallbackEyeHeight = 1.2f;

        void Awake()
        {
            VrMode.Forced = true;
            VrMode.DefaultRoom = m_DefaultRoom;
            SceneManager.sceneLoaded += OnLoaded;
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
                    Debug.LogError("VrShell: no XP scene to load (build index 1 is empty).", this);
                    yield break;
                }
                load = SceneManager.LoadSceneAsync(1, LoadSceneMode.Additive);
            }
            yield return load;
        }

        // Runs after the loaded scene's Awake / OnEnable, before its Start (XpBootstrap reads VrMode in Start).
        void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene == gameObject.scene)
                return;
            SceneManager.SetActiveScene(scene);   // Lighting, skybox and new objects belong to the XP's scene.
            foreach (var typeName in m_DisableInXp)
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var b in root.GetComponentsInChildren<Behaviour>(true))
                        if (b != null && b.GetType().Name == typeName)
                            b.enabled = false;

            foreach (var root in scene.GetRootGameObjects())
                foreach (var origin in root.GetComponentsInChildren<XROrigin>(true))
                {
                    if (m_FloorOrigin && FloorSupported())
                        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                    else
                        origin.CameraYOffset = m_FallbackEyeHeight;   // Device origin: y = 0 is the eyes.
                    if (origin.Camera != null)
                        MakeOpaque(origin.Camera);
                }
        }

        static readonly System.Collections.Generic.List<UnityEngine.XR.XRInputSubsystem> s_Inputs = new();

        static bool FloorSupported()
        {
            SubsystemManager.GetSubsystems(s_Inputs);
            foreach (var input in s_Inputs)
                if ((input.GetSupportedTrackingOriginModes() & UnityEngine.XR.TrackingOriginModeFlags.Floor) != 0)
                    return true;
            return false;
        }

        void MakeOpaque(Camera camera)
        {
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(m_Background.r, m_Background.g, m_Background.b, 1f);
        }
    }
}
