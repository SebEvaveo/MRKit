using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Evaveo.MRKit.Phone
{
    /// <summary>
    /// Téléphone : lit la session AR (suivi, raison d'un échec), les plans horizontaux et les gestes, nourrit
    /// <see cref="PhoneTableGuide"/> et publie la pose choisie dans <see cref="PhoneMode"/>. Toucher une table = y
    /// poser le plateau (aperçu, à la taille de la fiche) ; glisser un doigt = le déplacer ; tourner à deux doigts = orientation ; « Valider » = fin de l'étape.
    /// </summary>
    public sealed class PhoneTablePlacer : MonoBehaviour
    {
        [SerializeField, Tooltip("Raycasts against the detected planes (on the AR origin).")]
        ARRaycastManager m_Raycasts;

        [SerializeField, Tooltip("Horizontal plane detection (on the AR origin); its planes are hidden once the board is validated.")]
        ARPlaneManager m_Planes;

        [SerializeField, Tooltip("AR camera (screen rays, distance to the table).")]
        Camera m_Camera;

        [SerializeField, Min(5f), Tooltip("Seconds of scanning without a table before the stronger hints and « Recommencer ».")]
        float m_SlowAfterSeconds = 20f;

        [SerializeField, Min(0.05f), Tooltip("Closer than this to the table (meters), « trop près » is shown.")]
        float m_TooClose = 0.25f;

        [SerializeField, Min(0.5f), Tooltip("Farther than this from the table (meters), « trop loin » is shown.")]
        float m_TooFar = 3f;

        [SerializeField, Min(0f), Tooltip("Largest finger travel (pixels) for a touch to count as a tap.")]
        float m_TapSlop = 25f;

        readonly PhoneTableGuide m_Guide = new();
        readonly List<ARRaycastHit> m_Hits = new();
        Pose m_Pose;
        float m_Scale = 1f;
        bool m_HasPose;
        float m_StartAngle;
        float m_StartYaw;
        bool m_Pinching;
        bool m_Dragging;

        public PhoneTableGuide Guide => m_Guide;

        void OnEnable()
        {
            EnhancedTouchSupport.Enable();
            m_Guide.SlowAfterSeconds = m_SlowAfterSeconds;
        }

        void OnDisable() => EnhancedTouchSupport.Disable();

        void Update()
        {
            // Rien avant l'étape « table » (bibliothèque du Hub, accueil) : ni guide, ni contours, ni gestes.
            if (!PhoneMode.Requested)
            {
                ShowPlanes(false);
                return;
            }
            var input = new PhoneScanInput
            {
                CameraGranted = CameraGranted(),
                Tracking = ARSession.state == ARSessionState.SessionTracking,
                Issue = IssueOf(ARSession.state, ARSession.notTrackingReason),
                PlaneFound = AnyTable(),
            };
            if (input.Tracking && input.Issue == PhoneScanIssue.None)
                input.Issue = DistanceIssue();

            var state = m_Guide.State;
            if (state is PhoneGuideState.Scan or PhoneGuideState.Found or PhoneGuideState.Adjust)
                input.Tapped = ReadGestures();
            m_Guide.Tick(Time.deltaTime, input);

            PhoneMode.SetHidden(m_Guide.HideBoard);
            ShowPlanes(m_Guide.ShowPlanes);
        }

        void ShowPlanes(bool show)
        {
            if (m_Planes == null)
                return;
            foreach (var plane in m_Planes.trackables)
                if (plane.gameObject.activeSelf != show)
                    plane.gameObject.SetActive(show);
        }

        public void Validate()
        {
            m_Guide.Validate();
            PhoneMode.Validate();
        }

        public void Restart()
        {
            m_Guide.Restart();
            m_HasPose = false;
            m_Scale = 1f;
            PhoneMode.Reset();
        }

        /// <summary>Ouvre la page de l'app dans les réglages Android (autorisation caméra refusée).</summary>
        public void OpenSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
            using var uriClass = new AndroidJavaClass("android.net.Uri");
            using var uri = uriClass.CallStatic<AndroidJavaObject>("fromParts", "package", Application.identifier, null);
            using var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri);
            activity.Call("startActivity", intent);
#endif
        }

        static bool CameraGranted()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // ARCore demande la caméra au démarrage de la session ; refusée, la session ne suit jamais.
            return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera)
                   || ARSession.state < ARSessionState.Ready;
#else
            return true;
#endif
        }

        static PhoneScanIssue IssueOf(ARSessionState state, NotTrackingReason reason)
        {
            if (state == ARSessionState.SessionTracking)
                return PhoneScanIssue.None;
            return reason switch
            {
                NotTrackingReason.InsufficientLight => PhoneScanIssue.TooDark,
                NotTrackingReason.ExcessiveMotion => PhoneScanIssue.TooFast,
                NotTrackingReason.InsufficientFeatures => PhoneScanIssue.NoFeatures,
                _ => PhoneScanIssue.Initializing,
            };
        }

        bool AnyTable()
        {
            if (m_Planes == null)
                return false;
            foreach (var plane in m_Planes.trackables)
                if (plane.alignment == PlaneAlignment.HorizontalUp && plane.trackingState == TrackingState.Tracking)
                    return true;
            return false;
        }

        /// <summary>Distance à la table au centre de l'écran : trop près / trop loin (sinon rien).</summary>
        PhoneScanIssue DistanceIssue()
        {
            if (m_Raycasts == null || m_Camera == null)
                return PhoneScanIssue.None;
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (!m_Raycasts.Raycast(centre, m_Hits, TrackableType.PlaneWithinPolygon))
                return PhoneScanIssue.None;
            var d = m_Hits[0].distance;
            return d < m_TooClose ? PhoneScanIssue.TooClose : d > m_TooFar ? PhoneScanIssue.TooFar : PhoneScanIssue.None;
        }

        /// <summary>Tap sur une table (pose), pincement et rotation à deux doigts (aperçu). Vrai si une pose a été prise.</summary>
        bool ReadGestures()
        {
            var touches = Touch.activeTouches;
            if (touches.Count >= 2 && m_HasPose)
            {
                var a = touches[0].screenPosition;
                var b = touches[1].screenPosition;
                var angle = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
                if (!m_Pinching)
                {
                    m_Pinching = true;
                    m_StartAngle = angle;
                    m_StartYaw = m_Pose.rotation.eulerAngles.y;
                }
                // Doigts tournés dans le sens horaire à l'écran = plateau tourné dans le sens horaire vu d'en haut.
                m_Pose.rotation = Quaternion.Euler(0f, m_StartYaw - Mathf.DeltaAngle(m_StartAngle, angle), 0f);
                PhoneMode.SetTable(m_Pose, m_Scale);
                return false;
            }
            if (touches.Count == 0)
            {
                m_Pinching = false;
                m_Dragging = false;
            }
            if (touches.Count != 1 || m_Pinching)
                return false;
            var touch = touches[0];
            // Un doigt qui glisse déplace le plateau déjà posé sur le plan de la table (réglage fin), sans le reposer.
            if (m_HasPose && (m_Dragging || (touch.screenPosition - touch.startScreenPosition).magnitude > m_TapSlop))
            {
                if (!m_Dragging && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touch.touchId))
                    return false;
                m_Dragging = true;
                if (m_Raycasts != null && m_Raycasts.Raycast(touch.screenPosition, m_Hits, TrackableType.PlaneWithinInfinity))
                {
                    m_Pose = new Pose(new Vector3(m_Hits[0].pose.position.x, m_Pose.position.y, m_Hits[0].pose.position.z), m_Pose.rotation);
                    PhoneMode.SetTable(m_Pose, m_Scale);
                }
                return false;
            }
            if (touch.phase != UnityEngine.InputSystem.TouchPhase.Ended)
                return false;
            if ((touch.screenPosition - touch.startScreenPosition).magnitude > m_TapSlop)
                return false;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touch.touchId))
                return false;   // Touché un bouton du guide, pas la table.
            if (m_Raycasts == null || !m_Raycasts.Raycast(touch.screenPosition, m_Hits, TrackableType.PlaneWithinPolygon))
                return false;
            var hit = m_Hits[0];
            if (m_Planes != null && m_Planes.GetPlane(hit.trackableId) is { } plane && plane.alignment != PlaneAlignment.HorizontalUp)
                return false;
            // Plateau tourné vers l'utilisateur : son avant (Z) part du téléphone, comme « devant moi » au casque.
            var forward = Vector3.ProjectOnPlane(hit.pose.position - m_Camera.transform.position, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
                forward = Vector3.forward;
            m_Pose = new Pose(hit.pose.position, m_HasPose ? m_Pose.rotation : Quaternion.LookRotation(forward.normalized, Vector3.up));
            m_HasPose = true;
            PhoneMode.SetTable(m_Pose, m_Scale);
            return true;
        }
    }
}
