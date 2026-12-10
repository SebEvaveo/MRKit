using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.SceneManagement;

namespace Evaveo.MRKit.Phone
{
    /// <summary>
    /// Entrée de la variante téléphone, seule dans la scène Kit <c>PhoneShell.unity</c> : session AR (ARCore), origine
    /// et caméra AR du téléphone, détection des plans horizontaux, accompagnement de la pose (<see cref="PhoneTablePlacer"/>,
    /// <see cref="PhoneGuideUI"/>) et panneaux à plat (<c>DesktopScreenUI</c>). Charge ensuite la scène de l'XP
    /// (index 1 du build ; dans l'Editor, la scène de la clé <see cref="EditorSceneKey"/>) : la même que le casque. Son
    /// rig XR et sa session AR sont coupés dès le chargement (ils viseraient le casque).
    /// </summary>
    public sealed class PhoneShell : MonoBehaviour
    {
        public const string EditorSceneKey = "GodMode.Phone.Scene";

        [SerializeField, Tooltip("Components (type names) of the XP scene turned off before its rig: a second AR session or " +
                                 "camera background would fight the phone's.")]
        string[] m_DisableFirst = { "ARSession", "ARShaderOcclusion", "ARCameraBackground", "AROcclusionManager", "EnvironmentDepthOcclusion" };

        [SerializeField, Tooltip("Keep the shell (AR session, camera, guide) across scene loads: the Hub loads each XP with " +
                                 "LoadSceneMode.Single.")]
        bool m_Persistent = true;

        float m_NextInputCheck;

        void Awake()
        {
            PhoneMode.Forced = true;
            PhoneMode.Reset(clearRequest: true);
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            SceneManager.sceneLoaded += OnLoaded;
            if (m_Persistent && Application.isPlaying)
                foreach (var root in gameObject.scene.GetRootGameObjects())
                    DontDestroyOnLoad(root);
        }

        void OnDestroy() => SceneManager.sceneLoaded -= OnLoaded;

        // Comme le shell bureau : les actions d'interface (toucher = Point / Click) sont activées par l'InputActionManager
        // du rig XR de l'XP, que ce shell éteint. Revu deux fois par seconde : une XP chargée plus tard peut créer son
        // propre EventSystem.
        void Update()
        {
            if (Time.unscaledTime < m_NextInputCheck)
                return;
            m_NextInputCheck = Time.unscaledTime + 0.5f;
            // Le module d'entrée XR de l'XP ne lit pas l'écran tactile (rayons, souris) : remplacé par le module
            // Input System, qui gère le toucher. Revu deux fois par seconde : une XP chargée plus tard (Hub) peut créer
            // son propre EventSystem.
            var system = UnityEngine.EventSystems.EventSystem.current;
            if (system == null)
                return;
            if (system.TryGetComponent<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>(out var xr) && xr.enabled)
                xr.enabled = false;
            if (!system.TryGetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>(out var touch))
            {
                touch = system.gameObject.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
                touch.AssignDefaultActions();
            }
            if (!touch.enabled)
                touch.enabled = true;
        }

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
                    Debug.LogError("PhoneShell: no XP scene to load (build index 1 is empty).", this);
                    yield break;
                }
                load = SceneManager.LoadSceneAsync(1, LoadSceneMode.Additive);
            }
            yield return load;
        }

        // Après Awake / OnEnable de la scène chargée, avant son Start : l'XP cherche sa caméra dans Start.
        void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene == gameObject.scene)
                return;
            SceneManager.SetActiveScene(scene);
            foreach (var root in scene.GetRootGameObjects())
                foreach (var b in root.GetComponentsInChildren<Behaviour>(true))
                    if (b != null && System.Array.IndexOf(m_DisableFirst, b.GetType().Name) >= 0)
                        b.enabled = false;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var origin in root.GetComponentsInChildren<XROrigin>(true))
                    if (origin.gameObject.scene == scene)
                        origin.gameObject.SetActive(false);
            // Les sous-systèmes ARCore (session, caméra, plans) sont partagés : éteindre la session ou l'ARCameraManager de
            // l'XP les arrête aussi pour le shell (vu le 2026-12-10 : caméra fermée 0,3 s après son ouverture, écran noir).
            // On relance ceux du shell une frame plus tard.
            StartCoroutine(RestartShellAR());
        }

        IEnumerator RestartShellAR()
        {
            yield return null;
            var own = new System.Collections.Generic.List<Behaviour>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var b in root.GetComponentsInChildren<Behaviour>(true))
                    if (b != null && b.enabled && b.GetType().Namespace == "UnityEngine.XR.ARFoundation")
                        own.Add(b);
            // Session d'abord (éteinte en dernier, rallumée en premier), puis les gestionnaires.
            own.Sort((x, y) => (y is ARSession).CompareTo(x is ARSession));
            for (var i = own.Count - 1; i >= 0; i--)
                own[i].enabled = false;
            foreach (var b in own)
                b.enabled = true;
            Debug.Log($"[MRKit] phone: AR du shell relancée ({own.Count} composants)");
        }
    }
}
