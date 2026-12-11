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

        [Header("Table edges (raw depth)")]
        [SerializeField, Tooltip("Environment depth (on the AR camera). Empty: no edge proposal, a tap places the board as before.")]
        AROcclusionManager m_Occlusion;

        [SerializeField, Tooltip("Camera intrinsics, to turn depth pixels into 3D points (on the AR camera).")]
        ARCameraManager m_CameraManager;

        [SerializeField, Tooltip("Ask ARCore for raw (unsmoothed) depth during the table step: sharper table edges. Restored once validated.")]
        bool m_RawDepth = true;

        [SerializeField, Tooltip("Optional outline of the proposed table top (a LineRenderer prefab, 4 corners, loop).")]
        LineRenderer m_OutlinePrefab;

        [SerializeField, Min(0.005f), Tooltip("Depth points kept within this distance (meters) of the table height.")]
        float m_PlaneBand = 0.03f;

        [SerializeField, Min(0.3f), Tooltip("Depth points kept within this horizontal distance (meters) of the detected table.")]
        float m_SearchRadius = 1.5f;

        [SerializeField, Range(1, 16), Tooltip("Read one depth pixel out of this many, in each direction.")]
        int m_DepthStride = 3;

        [SerializeField, Min(50), Tooltip("Points on the table needed before edges are proposed.")]
        int m_MinPoints = 400;

        [SerializeField, Min(0.1f), Tooltip("Seconds between two edge fits.")]
        float m_FitInterval = 0.5f;

        [SerializeField, Min(0.01f), Tooltip("A tap closer than this (meters) to a proposed corner or edge picks it as a corner.")]
        float m_SnapRadius = 0.07f;

        [SerializeField, Min(0f), Tooltip("Two corners touched without a matching proposal: board centre this far (meters) inside the edge.")]
        float m_EdgeInset = 0.3f;

        readonly PhoneTableGuide m_Guide = new();
        readonly PhoneDepthPoints m_Depth = new();
        TableRect? m_Proposal;
        Vector3? m_FirstCorner;
        float m_NextFit;
        LineRenderer m_Outline;
        bool m_SmoothingSaved;
        bool m_SavedSmoothing;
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
                ShowOutline(false);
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
            var choosing = state is PhoneGuideState.Scan or PhoneGuideState.Found or PhoneGuideState.Adjust;
            if (choosing)
            {
                UseRawDepth(true);
                // Table choisie : on ne cherche plus d'autre table (bords figés, plans cachés).
                if (input.Tracking && input.PlaneFound && !m_HasPose)
                    UpdateProposal();
                input.Tapped = ReadGestures();
            }
            input.Proposal = m_Proposal.HasValue;
            input.CornerPending = m_FirstCorner.HasValue;
            m_Guide.Tick(Time.deltaTime, input);

            PhoneMode.SetHidden(m_Guide.HideBoard);
            ShowPlanes(m_Guide.ShowPlanes && !m_HasPose);
            ShowOutline(m_Guide.ShowPlanes && m_Proposal.HasValue);
            if (!m_Guide.ShowPlanes)
                UseRawDepth(false);
        }

        /// <summary>Accumule les points de profondeur sur la table vue au centre de l'écran et réajuste les bords proposés.</summary>
        void UpdateProposal()
        {
            if (m_Occlusion == null || m_Raycasts == null || m_Camera == null)
                return;
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector3 around;
            float height;
            if (m_Proposal is { } p)
            {
                around = p.Center;
                height = p.Center.y;
            }
            else if (m_Raycasts.Raycast(centre, m_Hits, TrackableType.PlaneWithinPolygon))
            {
                around = m_Hits[0].pose.position;
                height = around.y;
            }
            else
                return;
            m_Depth.Sample(m_Occlusion, m_CameraManager, m_Camera.transform, height, m_PlaneBand * 2f, around, m_SearchRadius, m_DepthStride);
            if (Time.unscaledTime < m_NextFit)
                return;
            m_NextFit = Time.unscaledTime + m_FitInterval;
            if (TableEdgeFit.Fit(m_Depth.Points, m_PlaneBand, m_MinPoints, out var rect))
                m_Proposal = rect;
        }

        /// <summary>Point du plan horizontal de la table (proposée ou du premier coin) sous le doigt.</summary>
        bool TableTapPoint(Vector2 screen, out Vector3 point)
        {
            point = default;
            var height = m_FirstCorner?.y ?? m_Proposal?.Center.y;
            if (height == null || m_Camera == null)
                return false;
            var ray = m_Camera.ScreenPointToRay(screen);
            if (!new Plane(Vector3.up, new Vector3(0f, height.Value, 0f)).Raycast(ray, out var t) || t > m_TooFar * 2f)
                return false;
            point = ray.GetPoint(t);
            return true;
        }

        /// <summary>
        /// Toucher avec des bords proposés. Intérieur de la table = la proposition est acceptée (bord le plus proche
        /// de l'utilisateur = avant). Près d'un bord ou d'un coin, ou hors de la table = un coin (aimanté), puis le
        /// second coin du même bord donne la pose. Vrai si une pose a été prise.
        /// </summary>
        bool EdgeTap(Vector3 p)
        {
            var viewer = m_Camera.transform.position;
            if (m_FirstCorner is { } a)
            {
                var b = TableEdgeFit.Snap(p, m_Proposal, m_SnapRadius, out _);
                m_FirstCorner = null;
                if (Vector3.ProjectOnPlane(b - a, Vector3.up).magnitude < 0.1f)
                    return false;   // Même coin touché deux fois : annulé.
                return PlaceAt(TableEdgeFit.PoseFromEdge(a, b, viewer, m_Proposal, m_EdgeInset));
            }
            if (m_Proposal is not { } r)
                return false;
            var corner = TableEdgeFit.Snap(p, r, m_SnapRadius, out var snapped);
            var local = Quaternion.Euler(0f, -r.Yaw, 0f) * (p - r.Center);
            var toEdge = Mathf.Min(r.HalfSize.x - Mathf.Abs(local.x), r.HalfSize.y - Mathf.Abs(local.z));
            if (snapped || toEdge < m_SnapRadius)
            {
                m_FirstCorner = snapped ? corner : p;
                return false;
            }
            // Intérieur : bord dont le milieu est le plus proche de l'utilisateur.
            var best = 0;
            var bestD = float.MaxValue;
            for (var i = 0; i < 4; i++)
            {
                var d = ((r.Corner(i) + r.Corner((i + 1) % 4)) * 0.5f - viewer).sqrMagnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }
            return PlaceAt(TableEdgeFit.PoseFromEdge(r.Corner(best), r.Corner((best + 1) % 4), viewer, r, m_EdgeInset));
        }

        bool PlaceAt(Pose pose)
        {
            m_Pose = pose;
            m_HasPose = true;
            PhoneMode.SetTable(m_Pose, m_Scale);
            return true;
        }

        void ShowOutline(bool show)
        {
            if (m_OutlinePrefab == null)
                return;
            if (m_Outline == null)
            {
                if (!show)
                    return;
                m_Outline = Instantiate(m_OutlinePrefab);
                m_Outline.loop = true;
                m_Outline.positionCount = 4;
            }
            m_Outline.gameObject.SetActive(show);
            if (show && m_Proposal is { } r)
                for (var i = 0; i < 4; i++)
                    m_Outline.SetPosition(i, r.Corner(i) + Vector3.up * 0.003f);
        }

        void UseRawDepth(bool raw)
        {
            if (m_Occlusion == null || !m_RawDepth)
                return;
            if (raw && !m_SmoothingSaved)
            {
                m_SavedSmoothing = m_Occlusion.environmentDepthTemporalSmoothingRequested;
                m_SmoothingSaved = true;
                m_Occlusion.environmentDepthTemporalSmoothingRequested = false;
            }
            else if (!raw && m_SmoothingSaved)
            {
                m_Occlusion.environmentDepthTemporalSmoothingRequested = m_SavedSmoothing;
                m_SmoothingSaved = false;
            }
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
            m_Proposal = null;
            m_FirstCorner = null;
            m_Depth.Clear();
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
            if (m_Raycasts == null)
                return false;
            // Bords proposés : les coins sont souvent hors du contour ARCore (plus petit que la table), d'où le plan infini.
            if ((m_Proposal.HasValue || m_FirstCorner.HasValue)
                && TableTapPoint(touch.screenPosition, out var onTable))
            {
                if (EdgeTap(onTable))
                    return true;
                if (m_FirstCorner.HasValue)
                    return false;   // Premier coin pris : le second est attendu.
            }
            if (!m_Raycasts.Raycast(touch.screenPosition, m_Hits, TrackableType.PlaneWithinPolygon))
                return false;
            var hit = m_Hits[0];
            if (m_Planes != null && m_Planes.GetPlane(hit.trackableId) is { } plane && plane.alignment != PlaneAlignment.HorizontalUp)
                return false;
            // Plateau tourné vers l'utilisateur : son avant (Z) part du téléphone, comme « devant moi » au casque.
            var forward = Vector3.ProjectOnPlane(hit.pose.position - m_Camera.transform.position, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
                forward = Vector3.forward;
            // Plateau calé sur le milieu de la table touchée (centre du plan détecté), à la hauteur du toucher.
            var at = hit.pose.position;
            if (!m_HasPose && m_Planes != null && m_Planes.GetPlane(hit.trackableId) is { } table)
                at = new Vector3(table.center.x, at.y, table.center.z);
            m_Pose = new Pose(at, m_HasPose ? m_Pose.rotation : Quaternion.LookRotation(forward.normalized, Vector3.up));
            m_HasPose = true;
            PhoneMode.SetTable(m_Pose, m_Scale);
            return true;
        }
    }
}
