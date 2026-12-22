using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Permissions;
using Evaveo.MRKit.Table;
using Unity.XR.CoreUtils;
using Unity.XR.OpenXR.Features.PICOSupport;
using Unity.XR.PXR;
using UnityEngine;

namespace Evaveo.MRKit.Platform.Pico
{
    /// <summary>
    /// Scan de pièce PICO (Scene Capture, app système « Room Capture ») lu par l'API native du SDK PICO OpenXR : le SDK
    /// ne le passe pas à AR Foundation (seules les ancres y sont). Tables, meubles (boîtes 3D étiquetées) et murs
    /// (rectangles 2D) sont rendus sous les formes plates du Kit Table, en repère monde de l'<see cref="XROrigin"/>.
    /// Seuls les handles d'ancres sont gardés ; chaque lecture relocalise les ancres.
    /// </summary>
    public sealed class PicoRoomSource : MonoBehaviour, IRoomSource
    {
        public const string SpatialDataPermission = "com.picovr.permission.SPATIAL_DATA";

        // Boîtes et murs comme l'exemple officiel PICO (doc « Scene Capture », Unity OpenXR 1.4) : boîte 3D = enfant de
        // l'ancre, localPosition = sa position telle quelle, rotation = celle de l'ancre (« rotation not support » : le SDK
        // rend un quaternion nul) ; mur 2D centré sur l'ancre (« offset not support », (0, 0) relevé au casque).
        // Avant (2026-12-04) : z de la boîte inversé + rotation nulle composée = orientation de l'ancre perdue, table
        // relevée à 2,08 m du sol scanné.

        [SerializeField, Min(0f), Tooltip("Écart (m) entre le sol du scan et celui du casque au-delà duquel le scan est lu dans un autre " +
            "repère que l'app et ramené sur le sol du casque. En dessous, les deux sols sont juste réglés différemment : le scan fait foi.")]
        float m_MaxFloorGap = 0.6f;

        readonly List<ulong> m_Anchors = new();
        readonly HashSet<ulong> m_LoggedTables = new();
        bool m_Starting;
        bool m_Started;
        volatile bool m_Dirty;
        bool m_Querying;
        XROrigin m_Origin;

        public event Action Changed;

        // Hors Android (PC, navigateur, Editor), la bibliothèque native OpenXR peut manquer : l'appel lèverait
        // DllNotFoundException à chaque image (Hub PC, 2026-12-09).
#if UNITY_ANDROID && !UNITY_EDITOR
        public bool Available => !Evaveo.MRKit.Phone.PhoneMode.Active && PICOSceneCapture.isEnable;
#else
        public bool Available => Application.platform == RuntimePlatform.Android && !Evaveo.MRKit.Phone.PhoneMode.Active && PICOSceneCapture.isEnable;   // téléphone : pas d'OpenXR dans l'APK
#endif

        public string ScenePermission => SpatialDataPermission;

        public bool IsRoomTracked
        {
            get
            {
                foreach (var h in m_Anchors)
                    if (PXR_MixedReality.LocateAnchor(h, out _, out _) == PxrResult.SUCCESS)
                        return true;
                return false;
            }
        }

        void OnEnable() => OpenXRExtensions.SceneAnchorDataUpdated += OnSceneDataUpdated;

        void OnDisable() => OpenXRExtensions.SceneAnchorDataUpdated -= OnSceneDataUpdated;

        void OnDestroy() => RoomSources.Unregister(this);

        // Levé par le runtime, hors du thread principal : on ne fait que lever un drapeau.
        void OnSceneDataUpdated() => m_Dirty = true;

        void OnApplicationPause(bool paused)
        {
            if (!paused)
                m_Dirty = true;
        }

        void Update()
        {
            if (!Available)
                return;

            if (!m_Started && !m_Starting)
            {
                m_Starting = true;
                PermissionQueue.Request(SpatialDataPermission, StartProvider,
                    _ => { m_Starting = false; MRKitLog.Error("pico room: SPATIAL_DATA denied -- no scan data will come up"); });
                return;
            }

            if (m_Started && m_Dirty && !m_Querying)
            {
                m_Dirty = false;
                Query();
            }
        }

        async void StartProvider()
        {
            try
            {
                var result = await PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SceneCapture);
                m_Starting = false;
                if (result != PxrResult.SUCCESS)
                {
                    MRKitLog.Error($"pico room: scene capture provider did not start ({result})");
                    return;
                }
                m_Started = true;
                m_Dirty = true;
                MRKitLog.Ok("pico room: scene capture provider started");
            }
            catch (Exception e)
            {
                m_Starting = false;
                MRKitLog.Error($"pico room: scene capture provider failed: {e.Message}");
            }
        }

        async void Query()
        {
            m_Querying = true;
            try
            {
                var (result, anchors) = await PXR_MixedReality.QuerySceneAnchorAsync(System.Threading.CancellationToken.None);
                if (result != PxrResult.SUCCESS || anchors == null)
                {
                    MRKitLog.Warn($"pico room: scene query failed ({result})");
                    return;
                }

                var changed = anchors.Count != m_Anchors.Count;
                if (!changed)
                    foreach (var h in m_Anchors)
                        if (!anchors.ContainsKey(h)) { changed = true; break; }
                if (!changed)
                    return;

                m_Anchors.Clear();
                m_Anchors.AddRange(anchors.Keys);
                MRKitLog.Info($"pico room: {m_Anchors.Count} scene anchors");
                Changed?.Invoke();
            }
            catch (Exception e)
            {
                MRKitLog.Error($"pico room: scene query failed: {e.Message}");
            }
            finally
            {
                m_Querying = false;
            }
        }

        public bool RequestScan()
        {
            if (!Available)
                return false;
            Capture();
            return true;
        }

        async void Capture()
        {
            try
            {
                var result = await PXR_MixedReality.StartSceneCaptureAsync();
                MRKitLog.Info($"pico room: room capture closed ({result})");
                m_Dirty = true;
            }
            catch (Exception e)
            {
                MRKitLog.Error($"pico room: room capture failed: {e.Message}");
            }
        }

        public void ReadTables(List<ScannedTable> tables) => ReadBoxes(tables, true);

        public void ReadFurniture(List<ScannedTable> furniture) => ReadBoxes(furniture, false);

        void ReadBoxes(List<ScannedTable> list, bool tablesOnly)
        {
            list.Clear();
            foreach (var h in m_Anchors)
            {
                if (PXR_MixedReality.GetSceneSemanticLabel(h, out var label) != PxrResult.SUCCESS)
                    continue;
                if (tablesOnly ? label != PxrSemanticLabel.Table
                        : label is not (PxrSemanticLabel.Table or PxrSemanticLabel.Sofa or PxrSemanticLabel.Chair))
                    continue;
                if (!TryAnchorPose(h, out var anchorPos, out var anchorRot) ||
                    PXR_MixedReality.GetSceneBox3DData(h, out var boxPos, out var boxRot, out var extent) != PxrResult.SUCCESS)
                    continue;

                var centre = anchorPos + anchorRot * boxPos;
                var rot = anchorRot;
                if (label == PxrSemanticLabel.Table && m_LoggedTables.Add(h))
                    MRKitLog.Info($"pico room: table anchor {anchorPos:F2} rot {anchorRot.eulerAngles:F0}, box at {boxPos:F2} size {extent:F2} (box rotation {boxRot}, ignored)");
                if (TryFlatten(centre, rot, extent, out var table))
                {
                    table.Id1 = h;
                    list.Add(table);
                }
            }
        }

        /// <summary>
        /// Même lecture que <c>PlateRoomScan</c> pour une boîte AR Foundation : le dessus = les deux axes les plus à plat,
        /// gardés dans l'ordre de la boîte (jamais triés : le bruit d'inclinaison les échangerait d'une lecture à l'autre).
        /// </summary>
        static bool TryFlatten(Vector3 centre, Quaternion rot, Vector3 size, out ScannedTable table)
        {
            table = default;
            var right = rot * Vector3.right;
            var up = rot * Vector3.up;
            var forward = rot * Vector3.forward;
            var axes = new[] { (dir: right, length: size.x), (dir: up, length: size.y), (dir: forward, length: size.z) };
            var vertical = 0;
            for (var i = 1; i < 3; i++)
                if (Mathf.Abs(axes[i].dir.y) > Mathf.Abs(axes[vertical].dir.y))
                    vertical = i;
            var a0 = axes[vertical == 0 ? 1 : 0];
            var a1 = axes[vertical == 2 ? 1 : 2];

            var flat = Vector3.ProjectOnPlane(a0.dir, Vector3.up);
            if (flat.sqrMagnitude < 1e-6f)
                return false;
            var halfHeight = 0.5f * (Mathf.Abs(right.y) * size.x + Mathf.Abs(up.y) * size.y + Mathf.Abs(forward.y) * size.z);

            table = new ScannedTable
            {
                X = centre.x,
                Z = centre.z,
                Yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg,
                SizeA = a0.length,
                SizeB = a1.length,
                TopY = centre.y + halfHeight,
            };
            return true;
        }

        public void ReadWalls(List<WallSegment> walls)
        {
            walls.Clear();
            foreach (var h in m_Anchors)
            {
                if (PXR_MixedReality.GetSceneSemanticLabel(h, out var label) != PxrResult.SUCCESS || label != PxrSemanticLabel.Wall)
                    continue;
                if (!TryAnchorPose(h, out var anchorPos, out var anchorRot) ||
                    PXR_MixedReality.GetSceneBox2DData(h, out var offset, out var extent) != PxrResult.SUCCESS)
                    continue;

                // Rectangle dans le plan XY de l'ancre (normale = son Z).
                var local = offset;   // (0, 0) : le mur est centré sur son ancre (exemple PICO).
                var centre = anchorPos + anchorRot * new Vector3(local.x, local.y, 0f);
                var right = anchorRot * Vector3.right;
                var up = anchorRot * Vector3.up;
                var alongRight = Mathf.Abs(right.y) <= Mathf.Abs(up.y);
                var axis = Vector3.ProjectOnPlane(alongRight ? right : up, Vector3.up);
                if (axis.sqrMagnitude < 1e-6f)
                    continue;
                axis.Normalize();
                var half = 0.5f * (alongRight ? extent.x : extent.y);
                var a = centre - axis * half;
                var b = centre + axis * half;
                walls.Add(new WallSegment(a.x, a.z, b.x, b.z));
            }
        }

        /// <summary>
        /// Pose de l'ancre (déjà en repère Unity par le SDK) ramenée dans le monde de l'XROrigin, hauteur recalée sur le sol.
        /// Le SDK lit le scan dans son propre espace (<c>baseSpace = 0</c>), pas celui de l'app : à plat les positions
        /// collent, mais la hauteur est décalée (table relevée à 2,55 m, tête à 1,58 m, 2026-12-04). La hauteur prise
        /// au-dessus du sol scanné est reportée au-dessus du sol de l'XROrigin, quel que soit l'espace du SDK.
        /// Seulement pour un grand écart (<see cref="m_MaxFloorGap"/>) : un petit écart vient du sol réglé sur le casque, et la
        /// correction enfonçait la table (sols à 33 cm l'un de l'autre, plateau 33 cm sous la table, 2026-12-22).
        /// </summary>
        bool TryAnchorPose(ulong handle, out Vector3 position, out Quaternion rotation)
        {
            if (!TryRawPose(handle, out position, out rotation))
                return false;
            if (TryFloorCorrection(out var dy) && Corrects(dy))
                position.y += dy;
            return true;
        }

        bool Corrects(float dy) => Mathf.Abs(dy) > m_MaxFloorGap;

        public float AlternateHeight => TryFloorCorrection(out var dy) ? (Corrects(dy) ? -dy : dy) : 0f;

        float m_LoggedCorrection = float.NaN;

        /// <summary>Décalage vertical entre le sol du scan (ancre étiquetée Floor) et le sol de l'XROrigin.</summary>
        bool TryFloorCorrection(out float dy)
        {
            dy = 0f;
            if (m_Origin == null)
                m_Origin = FindAnyObjectByType<XROrigin>();
            if (m_Origin == null)
                return false;
            foreach (var h in m_Anchors)
            {
                if (PXR_MixedReality.GetSceneSemanticLabel(h, out var label) != PxrResult.SUCCESS || label != PxrSemanticLabel.Floor)
                    continue;
                if (!TryRawPose(h, out var floor, out _))
                    continue;
                dy = m_Origin.transform.position.y - floor.y;
                if (TableHeights.FloorGap(dy))
                    MRKitLog.Info("pico room: the floor moved, table height to check again");
                if (float.IsNaN(m_LoggedCorrection) || Mathf.Abs(dy - m_LoggedCorrection) > 0.05f)
                {
                    m_LoggedCorrection = dy;
                    MRKitLog.Info($"pico room: scanned floor at y {floor.y:F2}, app floor at y {m_Origin.transform.position.y:F2}: {(Corrects(dy) ? "heights moved by" : "scan kept, gap")} {dy:+0.00;-0.00} m");
                }
                return true;
            }
            return false;
        }

        bool TryRawPose(ulong handle, out Vector3 position, out Quaternion rotation)
        {
            if (PXR_MixedReality.LocateAnchor(handle, out position, out rotation) != PxrResult.SUCCESS)
                return false;
            if (m_Origin == null)
                m_Origin = FindAnyObjectByType<XROrigin>();
            var space = m_Origin != null ? m_Origin.TrackablesParent : null;
            if (space != null)
            {
                position = space.TransformPoint(position);
                rotation = space.rotation * rotation;
            }
            return true;
        }
    }
}
