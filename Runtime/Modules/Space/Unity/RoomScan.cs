using Evaveo.MRKit.Core;
using Evaveo.MRKit.Permissions;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if !UNITY_WEBGL
using UnityEngine.XR.OpenXR.Features.Meta;
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Room scan and anchors for the sandbox: makes sure the AR managers the card anchors rely on
    /// exist, and launches Meta's Space Setup from a panel button.
    /// <para>
    /// Same sequence as <c>RoomSetupGate</c> in Game.unity, without the gating: the
    /// <c>USE_SCENE</c> permission must be granted at runtime first, otherwise the scan runs and no
    /// bounding box ever shows up, silently.
    /// </para>
    /// </summary>
    public class RoomScan : MonoBehaviour
    {

        [SerializeField]
        [Tooltip("Re-check the room every time the app resumes from a pause (headset slept then woke). " +
                 "Quest relocalises on wake and every pose from before is suspect.")]
        bool m_RecheckOnWake = true;

        [SerializeField]
        [Tooltip("How long to wait after wake for the scanned room to be tracked again before " +
                 "launching Meta's Space Setup.")]
        float m_WakeRoomTimeoutSeconds = 12f;

        ARSession m_Session;
        ARBoundingBoxManager m_Boxes;
        ARPlaneManager m_Planes;
        bool m_Paused;
        Coroutine m_WakeCheck;
        IRoomSource m_Source;

        /// <summary>True while the room is being checked again after a wake.</summary>
        public bool IsRecheckingAfterWake => m_WakeCheck != null;

        /// <summary>
        /// Raised once the room is tracked again after a wake (or after Space Setup was relaunched
        /// for it). Everything placed before the sleep must be placed again from here.
        /// </summary>
        public event System.Action RoomFoundAfterWake;

        /// <summary>Scanned boxes appeared or went (a new scan), not the pose updates of the same boxes.</summary>
        public event System.Action BoxesAddedOrRemoved;

        void Start()
        {
            if (Evaveo.MRKit.Desktop.DesktopMode.Active)
            {
                MRKitLog.Info("room: browser variant, no room, no anchors");
                return;
            }
            if (Evaveo.MRKit.VR.VrMode.Active)
            {
                MRKitLog.Info("room: full VR, no scan (virtual room)");
                return;
            }
            var origin = FindAnyObjectByType<XROrigin>();
            if (origin == null)
            {
                MRKitLog.Error("room: no XROrigin, anchors and room scan unavailable");
                return;
            }

            m_Session = FindAnyObjectByType<ARSession>();
            if (m_Session == null)
            {
                m_Session = new GameObject("AR Session", typeof(ARSession)).GetComponent<ARSession>();
                MRKitLog.Info("room: created an ARSession");
            }

            if (FindAnyObjectByType<ARAnchorManager>() == null)
            {
                origin.gameObject.AddComponent<ARAnchorManager>();
                MRKitLog.Info("room: added an ARAnchorManager to the XROrigin");
            }

            m_Boxes = FindAnyObjectByType<ARBoundingBoxManager>();
            if (m_Boxes == null)
            {
                m_Boxes = origin.gameObject.AddComponent<ARBoundingBoxManager>();
                MRKitLog.Info("room: added an ARBoundingBoxManager to the XROrigin");
            }
            m_Boxes.trackablesChanged.AddListener(OnBoxesChanged);
            m_Planes = FindAnyObjectByType<ARPlaneManager>();

            // Casque dont le scan ne passe pas par AR Foundation (PICO) : sa source remplace boîtes et plans.
            ResolveSource();

            // Ask up front, so the room already scanned on this headset shows up without a button press. One frame
            // later: the platform modules (PICO room source) are installed by then.
            StartCoroutine(RequestAfterInstall());
        }

        System.Collections.IEnumerator RequestAfterInstall()
        {
            yield return null;
            RequestPermission(null);
        }

        void OnDestroy()
        {
            if (m_Boxes != null)
                m_Boxes.trackablesChanged.RemoveListener(OnBoxesChanged);
            if (m_Source != null)
                m_Source.Changed -= OnSourceChanged;
        }

        void OnSourceChanged() => BoxesAddedOrRemoved?.Invoke();

        /// <summary>
        /// Headset slept and woke: the Device origin may have moved and the board, panels and anchors
        /// with it. Re-check the room with no exception: permission, then a tracked scanned room
        /// (Space Setup when it does not come back), then tell listeners to place everything again.
        /// </summary>
        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                m_Paused = true;
                return;
            }

            if (!m_Paused)
                return;
            m_Paused = false;

            // The Editor has no Quest runtime to relocalise: nothing to re-check there.
            if (!m_RecheckOnWake || Application.isEditor)
                return;
            // A permission dialog paused the app, the headset did not sleep: re-checking would ask again, reopen the
            // dialog and pause again, forever (Hub, 2026-12-03: the image flickered and passthrough was lost).
            if (Evaveo.MRKit.Permissions.PermissionQueue.IsAsking ||
                (Evaveo.MRKit.Permissions.PermissionQueue.LastAnsweredAt >= 0f &&
                 Time.realtimeSinceStartup - Evaveo.MRKit.Permissions.PermissionQueue.LastAnsweredAt < 2f))
            {
                MRKitLog.Info("room: resumed from a permission dialog, not a sleep: no re-check");
                return;
            }

            if (m_WakeCheck != null)
                StopCoroutine(m_WakeCheck);
            m_WakeCheck = StartCoroutine(RecheckAfterWake());
        }

        System.Collections.IEnumerator RecheckAfterWake()
        {
            MRKitLog.Info("room: woke from sleep, re-checking the room before trusting any pose");

            var granted = false;
            RequestPermission(() => granted = true);
            while (!granted)
                yield return null;

            var deadline = Time.unscaledTime + m_WakeRoomTimeoutSeconds;
            var scanRequested = false;
            while (!IsRoomTracked())
            {
                if (!scanRequested && Time.unscaledTime >= deadline)
                {
                    MRKitLog.Warn("room: the scanned room did not come back after wake, launching Space Setup");
                    RequestScan();
                    scanRequested = true;
                }
                yield return null;
            }

            MRKitLog.Ok("room: room tracked again after wake, placing everything again");
            m_WakeCheck = null;
            RoomFoundAfterWake?.Invoke();
        }

        /// <summary>The room counts once one of its scanned pieces (box or plane) is actively tracked.</summary>
        bool IsRoomTracked()
        {
            ResolveSource();
            if (m_Source != null)
                return m_Source.IsRoomTracked;
            if (m_Boxes != null)
                foreach (var box in m_Boxes.trackables)
                    if (box.trackingState == TrackingState.Tracking)
                        return true;

            if (m_Planes != null)
                foreach (var plane in m_Planes.trackables)
                    if (plane.trackingState == TrackingState.Tracking)
                        return true;

            return false;
        }

        public string Describe()
        {
            ResolveSource();
            if (m_Source != null)
            {
                var found = new System.Collections.Generic.List<ScannedTable>();
                m_Source.ReadTables(found);
                return $"{m_Source.GetType().Name}   tables: {found.Count}";
            }
            if (m_Boxes == null)
                return "no box manager";

            var tables = 0;
            foreach (var box in m_Boxes.trackables)
                if ((box.classifications & BoundingBoxClassifications.Table) != 0)
                    tables++;
            return $"boxes: {m_Boxes.trackables.count}   tables: {tables}";
        }

        /// <summary>Permission first, then Meta's Space Setup. Fire-and-forget: results arrive as boxes.</summary>
        public void RequestScan()
        {
            // An explicit action: asks again even after a refusal in this session (not after « don't ask again »).
            RequestPermission(askAgain: true, granted: () =>
            {
                ResolveSource();
                if (m_Source != null)
                {
                    MRKitLog.Info(m_Source.RequestScan() ? "room: headset room capture launched" : "room: room capture refused");
                    return;
                }
#if UNITY_WEBGL
                MRKitLog.Warn("room: no room scan in a browser build");
#else
                if (m_Session == null || m_Session.subsystem is not MetaOpenXRSessionSubsystem meta)
                {
                    MRKitLog.Error("room: no Meta OpenXR session subsystem, cannot launch the scan");
                    return;
                }

                MRKitLog.Info(meta.TryRequestSceneCapture()
                    ? "room: Space Setup launched"
                    : "room: Space Setup request refused by the runtime");
#endif
            });
        }

        /// <summary>
        /// The headset's own scan source (PICO), registered by its platform module. Read again until found: the module
        /// can install after this Start, and asking Meta's USE_SCENE on a PICO is refused for good (no table, ever).
        /// </summary>
        void ResolveSource()
        {
            if (m_Source != null || RoomSources.Current == null) return;
            m_Source = RoomSources.Current;
            m_Source.Changed += OnSourceChanged;
            MRKitLog.Info($"room: scan read from {m_Source.GetType().Name}");
        }

        void RequestPermission(System.Action granted, bool askAgain = false)
        {
            ResolveSource();
            var permission = m_Source?.ScenePermission ?? Evaveo.MRKit.Platform.Meta.MetaScene.ScenePermission;
            // Through the queue: asked while another dialog is up, Android drops the request with no dialog. A refusal
            // is remembered there: not asked again by itself, only by an explicit action (askAgain).
            PermissionQueue.Request(permission, granted,
                dontAskAgain => MRKitLog.Error(dontAskAgain
                    ? $"room: {permission} denied for good -- grant it in Settings > Apps > Permissions"
                    : $"room: {permission} denied -- no scan data will come up"), askAgain);
        }

        void OnBoxesChanged(ARTrackablesChangedEventArgs<ARBoundingBox> args)
        {
            foreach (var box in args.added)
                MRKitLog.Info($"room: box {box.classifications} {box.size.x:0.00}x{box.size.z:0.00} m");
            if (args.added.Count > 0 || args.removed.Count > 0)
                BoxesAddedOrRemoved?.Invoke();
        }
    }
}
