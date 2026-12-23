using Evaveo.MRKit.Core;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Puts the board on the real table, centred and lined up, from the room scan.
    /// <para>
    /// Source order: the biggest scanned Table box in reach (long side along the board's X, seat 0
    /// towards the player), otherwise in front of the player. Whatever the source, the board is then
    /// held by an <see cref="ARAnchor"/> under the origin's trackables, never by a raw world pose:
    /// that is what keeps it in place across a recentre, a sleep/wake, or coming back from Meta's
    /// Space Setup, which all reset the tracking origin.
    /// </para>
    /// <para>
    /// Uses the room already scanned on this headset; it never launches Space Setup by itself.
    /// </para>
    /// </summary>
    public class TablePlacement : MonoBehaviour
    {
        const float k_MaxTableDistance = 4f;
        static readonly Vector2 k_MinTableTop = new(0.9f, 0.6f);
        const float k_SquareRatio = 1.15f;
        const float k_SearchInterval = 0.5f;
        const float k_FallbackDistance = 1.2f;
        const float k_FallbackDrop = 0.7f;
        const float k_SnapDistance = 0.2f;

        public enum Source { None, Table, Front }

        [SerializeField]
        [Tooltip("While on a scanned table, how often its pose is re-read. Boxes surface late and are " +
                 "corrected by the runtime after a relocalisation (wake, recentre): the board follows.")]
        float m_FollowIntervalSeconds = 0.5f;

        [SerializeField]
        [Tooltip("Distance, in meters, the scanned table must have moved for the board to be re-placed.")]
        float m_FollowMoveThreshold = 0.03f;

        [SerializeField]
        [Tooltip("Angle, in degrees, the scanned table must have turned for the board to be re-placed.")]
        float m_FollowAngleThreshold = 3f;

        Pose m_TablePose;

        GameObject m_Prefab;
        Transform m_Board;
        Vector3 m_BoardCentreLocal;
        ARAnchor m_Anchor;
        ARBoundingBoxManager m_Boxes;
        float m_NextSearch;
        bool m_Hidden;
        bool m_Released;   // The board is driven by someone else (Release).

        public Source Current { get; private set; }

        /// <summary>The board is driven by someone else (<see cref="Release"/>).</summary>
        public bool Released => m_Released;

        /// <summary>Raised once, when the board is first spawned.</summary>
        public event System.Action<Transform> BoardSpawned;

        /// <summary>On: keep looking for a scanned table while the board is not on one.</summary>
        public bool AutoTable { get; set; } = true;

        public void Bind(GameObject prefab)
        {
            m_Prefab = prefab;
            if (m_Prefab == null)
                MRKitLog.Error("table: no board prefab assigned");
        }

        public string Describe()
        {
            var state = m_Anchor == null ? "" : m_Anchor.trackingState == TrackingState.Tracking ? " anchored" : $" anchor {m_Anchor.trackingState}";
            return $"{Current}{state}{(m_Hidden ? " hidden" : "")}";
        }

        RoomScan m_Room;

        // Caché par la commande (m_Hidden) ou retenu par le démarrage (rôle pas encore choisi).
        bool BoardShown => !m_Hidden && !Evaveo.MRKit.Core.Modules.BoardVisibility.Held;

        void OnBoardHold()
        {
            if (m_Board != null) m_Board.gameObject.SetActive(BoardShown);
        }

        void OnEnable() => Evaveo.MRKit.Core.Modules.BoardVisibility.Changed += OnBoardHold;

        void OnDisable() => Evaveo.MRKit.Core.Modules.BoardVisibility.Changed -= OnBoardHold;

        void Start()
        {
            if (Evaveo.MRKit.Phone.PhoneMode.Active)
                AutoTable = false;   // Téléphone : pas de scan, le plateau est posé au doigt (PhoneTablePlacer).
            m_Boxes = FindAnyObjectByType<ARBoundingBoxManager>();
            if (m_Boxes != null)
                m_Boxes.trackablesChanged.AddListener(OnBoxesChanged);

            m_Room = FindAnyObjectByType<RoomScan>();
            if (m_Room != null)
            {
                m_Room.RoomFoundAfterWake += OnRoomFoundAfterWake;
                m_Room.BoxesAddedOrRemoved += OnSourceChanged;
            }
        }

        void OnDestroy()
        {
            if (m_Boxes != null)
                m_Boxes.trackablesChanged.RemoveListener(OnBoxesChanged);
            if (m_Room != null)
            {
                m_Room.RoomFoundAfterWake -= OnRoomFoundAfterWake;
                m_Room.BoxesAddedOrRemoved -= OnSourceChanged;
            }
        }

        /// <summary>Scan d'un casque sans AR Foundation (PICO) changé : même suite qu'une boîte AR Foundation ajoutée.</summary>
        void OnSourceChanged()
        {
            if (RoomSources.Current == null || m_Released || !AutoTable)
                return;
            if (Current == Source.Table)
                MRKitLog.Info("table: room scan changed, re-reading the table");
            TryPlaceOnTable();
        }

        /// <summary>
        /// The headset slept and relocalised: the old anchor is not trusted, whatever placed the board.
        /// Start over from the scan (scanned table, else in front of the player).
        /// </summary>
        void OnRoomFoundAfterWake()
        {
            if (m_Board == null || m_Released)
                return;

            MRKitLog.Info("table: woke from sleep, placing the board again");
            if (m_Anchor != null)
                Destroy(m_Anchor.gameObject);
            m_Anchor = null;
            Current = Source.None;
            AutoTable = true;

            // No "in front of the player" fallback here: that put the board anywhere when the table was
            // not in view. Hidden until the table is found again; Update keeps searching, and FollowTable
            // then corrects it as the runtime refines the box.
            if (!TryPlaceOnTable())
            {
                m_Board.gameObject.SetActive(false);
                MRKitLog.Info("table: table not found yet after wake, board hidden until it is");
            }
        }

        // ---------------------------------------------------------------------------- buttons

        /// <summary>Re-reads the scan and puts the board on the table, if there is a usable one.</summary>
        public void PlaceOnTable()
        {
            AutoTable = true;
            if (!TryPlaceOnTable())
                MRKitLog.Warn("table: no usable scanned table in reach -- use FRONT");
        }

        public void PlaceInFront()
        {
            AutoTable = false;
            var head = Head();
            if (head == null)
                return;

            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
                forward = Vector3.forward;
            forward.Normalize();

            // Height from the head: in Device origin mode world y = 0 is the startup eye height, not the floor.
            var position = head.position + forward * k_FallbackDistance;
            position.y = head.position.y - k_FallbackDrop;
            Place(new Pose(position, Quaternion.LookRotation(forward, Vector3.up)), Source.Front);
        }

        /// <summary>
        /// Full VR: the board's visible centre on <paramref name="centre"/> (the virtual room's table). No scan search
        /// afterwards; the room is fixed in the world, so no anchor either.
        /// </summary>
        public void PlaceAt(Pose centre)
        {
            AutoTable = false;
            Place(centre, Source.Table);
        }

        /// <summary>
        /// Someone else drives the board from now on (the shared placement of a colocalised XP): the local anchor is
        /// dropped and this component never moves the board again. Without this both pinned the board every frame
        /// to two different poses, and it shook.
        /// </summary>
        public void Release()
        {
            m_Released = true;
            AutoTable = false;
            if (m_Anchor != null)
                Destroy(m_Anchor.gameObject);
            m_Anchor = null;
        }

        /// <summary>
        /// Takes the board back after a <see cref="Release"/> (a participant gone on alone): placed again on the scanned
        /// table, else in front of the player, and a scanned table found later still takes it.
        /// </summary>
        public void Reclaim()
        {
            if (!m_Released)
                return;
            m_Released = false;
            Current = Source.None;
            AutoTable = true;
            if (!TryPlaceOnTable())
            {
                PlaceInFront();
                AutoTable = true;
            }
            MRKitLog.Info($"table: board taken back ({Current})");
        }

        public void ToggleHidden()
        {
            m_Hidden = !m_Hidden;
            if (m_Board != null)
                m_Board.gameObject.SetActive(BoardShown);
            MRKitLog.Info($"table: board {(m_Hidden ? "hidden" : "shown")}");
        }

        // ----------------------------------------------------------------------------- update

        void Update()
        {
            if (m_Released)
                return;
            if (AutoTable && Current != Source.Table && Time.time >= m_NextSearch)
            {
                m_NextSearch = Time.time + k_SearchInterval;
                TryPlaceOnTable();
            }
            else if (AutoTable && Current == Source.Table && Time.time >= m_NextSearch)
            {
                m_NextSearch = Time.time + m_FollowIntervalSeconds;
                FollowTable();
            }
        }

        /// <summary>Pins the board on its anchor, after the runtime has updated the trackables.</summary>
        void LateUpdate()
        {
            if (m_Board == null || m_Anchor == null || m_Anchor.trackingState != TrackingState.Tracking)
                return;   // Waking up / relocalising: hold still rather than follow a bad pose.

            var root = new Pose(m_Anchor.transform.position - m_Anchor.transform.rotation * m_BoardCentreLocal,
                m_Anchor.transform.rotation);

            if (Vector3.Distance(m_Board.position, root.position) > k_SnapDistance ||
                Quaternion.Angle(m_Board.rotation, root.rotation) > 10f)
                m_Board.SetPositionAndRotation(root.position, root.rotation);
            else
            {
                var t = 1f - Mathf.Exp(-12f * Time.deltaTime);
                m_Board.SetPositionAndRotation(Vector3.Lerp(m_Board.position, root.position, t),
                    Quaternion.Slerp(m_Board.rotation, root.rotation, t));
            }
        }

        /// <summary>
        /// Boxes are replaced wholesale after a Space Setup: the old table disappears, a new one comes.
        /// A board that sat on a table follows the new one; the anchor keeps it put in between.
        /// </summary>
        void OnBoxesChanged(ARTrackablesChangedEventArgs<ARBoundingBox> args)
        {
            if (m_Released || !AutoTable || args.added.Count == 0)
                return;

            if (Current == Source.Table)
                MRKitLog.Info("table: room scan changed, re-reading the table");
            TryPlaceOnTable();
        }

        // -------------------------------------------------------------------------- placement

        /// <summary>
        /// Never trust the first table pose for good: a box can be found with a stale pose (just after
        /// a wake, before relocalisation) or a bigger table can show up once it enters the field of view.
        /// Keep re-reading the scan and re-place whenever the table moved. The heading stays the one the
        /// board already has (closest valid axis), so walking around the table never spins the board.
        /// </summary>
        void FollowTable()
        {
            var head = Head();
            if (head == null || !TryFindTableTop(head.position, out var pose, out var size))
                return;

            var square = Mathf.Max(size.x, size.y) < Mathf.Min(size.x, size.y) * k_SquareRatio;
            pose.rotation = ClosestHeading(pose.rotation, m_TablePose.rotation, square);
            if (Vector3.Distance(pose.position, m_TablePose.position) < m_FollowMoveThreshold &&
                Quaternion.Angle(pose.rotation, m_TablePose.rotation) < m_FollowAngleThreshold)
                return;

            MRKitLog.Info($"table: scanned table moved ({Vector3.Distance(pose.position, m_TablePose.position):0.00} m), board re-placed");
            Place(pose, Source.Table);
            m_TablePose = pose;
        }

        /// <summary>
        /// The turn of <paramref name="candidate"/> closest to <paramref name="current"/>: half turns only,
        /// quarter turns too on a near-square table (where both axes are valid headings).
        /// </summary>
        static Quaternion ClosestHeading(Quaternion candidate, Quaternion current, bool square)
        {
            var best = candidate;
            var bestAngle = float.MaxValue;
            var step = square ? 90f : 180f;
            for (var angle = 0f; angle < 360f; angle += step)
            {
                var turned = Quaternion.AngleAxis(angle, Vector3.up) * candidate;
                var delta = Quaternion.Angle(turned, current);
                if (delta < bestAngle)
                {
                    best = turned;
                    bestAngle = delta;
                }
            }
            return best;
        }

        bool TryPlaceOnTable()
        {
            var head = Head();
            if (head == null || !TryFindTableTop(head.position, out var pose, out var size))
                return false;

            m_TablePose = pose;

            MRKitLog.Ok($"table: scanned table {size.x:0.00} x {size.y:0.00} m, top at {pose.position:F2} (head {head.position:F2}), board centred on it");
            Place(pose, Source.Table);
            return true;
        }

        /// <summary>Anchors the board's visible centre at <paramref name="centre"/>.</summary>
        void Place(Pose centre, Source source)
        {
            if (!EnsureBoard())
                return;

            if (m_Anchor != null)
                Destroy(m_Anchor.gameObject);
            m_Anchor = null;

            if (Evaveo.MRKit.VR.VrMode.Active)
            {
                // Virtual room, fixed in the world: no anchor (no anchor subsystem is started either).
                m_Board.gameObject.SetActive(BoardShown);
                m_Board.SetPositionAndRotation(centre.position - centre.rotation * m_BoardCentreLocal, centre.rotation);
                Current = source;
                return;
            }

            var origin = FindAnyObjectByType<XROrigin>();
            var go = new GameObject("Board Anchor");
            if (origin != null && origin.TrackablesParent != null)
                go.transform.SetParent(origin.TrackablesParent, false);
            go.transform.SetPositionAndRotation(centre.position, centre.rotation);
            m_Anchor = go.AddComponent<ARAnchor>();

            m_Board.gameObject.SetActive(BoardShown);

            // Straight there now; LateUpdate takes over once the anchor tracks.
            m_Board.SetPositionAndRotation(centre.position - centre.rotation * m_BoardCentreLocal, centre.rotation);
            Current = source;
        }

        bool EnsureBoard()
        {
            if (m_Board != null)
                return true;
            if (m_Prefab == null)
                return false;

            m_Board = Instantiate(m_Prefab).transform;
            m_Board.name = m_Prefab.name;
            m_Board.gameObject.SetActive(BoardShown);
            m_BoardCentreLocal = MeasureCentre(m_Board);
            MRKitLog.Info($"table: board spawned, visible centre offset {m_BoardCentreLocal}, visible bottom {MeasureBottom(m_Board):+0.000;-0.000} m from its pivot (the pivot sits on the table top)");
            BoardSpawned?.Invoke(m_Board);
            return true;
        }

        /// <summary>
        /// Horizontal centre of what the board shows when it appears, in its own space (the root is not assumed centred).
        /// Hidden objects do not count, nor do characters (skinned meshes), effects and lines: they stand around the model
        /// or come and go. Counting them put the gallo-roman town 59 cm off the table (hidden guides, 2026-12-23).
        /// </summary>
        public static Vector3 MeasureCentre(Transform root)
        {
            var any = false;
            var bounds = new Bounds();
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r is not MeshRenderer || HeldByCharacter(r))
                    continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!any)
                return Vector3.zero;

            var local = root.InverseTransformPoint(bounds.center);
            local.y = 0f;
            return local;
        }

        /// <summary>An object in a character's hand (under an Animator that also drives a skinned mesh).</summary>
        static bool HeldByCharacter(Renderer r)
        {
            var animator = r.GetComponentInParent<Animator>();
            return animator != null && animator.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
        }

        /// <summary>Height of the lowest visible point above the board's pivot (board's local space), for the logs.</summary>
        static float MeasureBottom(Transform root)
        {
            var lowest = float.PositiveInfinity;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
                if (r.enabled)
                    lowest = Mathf.Min(lowest, root.InverseTransformPoint(r.bounds.min).y);
            return float.IsInfinity(lowest) ? 0f : lowest;
        }

        // ----------------------------------------------------------------------- table search

        /// <summary>Top centre of the biggest tracked, big-enough table in reach, board yawed to it.</summary>
        bool TryFindTableTop(Vector3 head, out Pose pose, out Vector2 topSize)
        {
            pose = default;
            topSize = default;
            if (RoomSources.Current != null)
                return TryFindSourceTableTop(head, out pose, out topSize);
            if (m_Boxes == null)
                m_Boxes = FindAnyObjectByType<ARBoundingBoxManager>();
            if (m_Boxes == null)
                return false;

            ARBoundingBox best = null;
            var bestArea = 0f;
            var bestDistance = float.MaxValue;
            var bestTracked = false;
            foreach (var box in m_Boxes.trackables)
            {
                // Limited is accepted: a scanned table out of view can report it while its pose is still
                // the room's. A Tracking box always wins, and FollowTable corrects as tracking improves.
                if ((box.classifications & BoundingBoxClassifications.Table) == 0 ||
                    box.trackingState == TrackingState.None)
                    continue;
                var tracked = box.trackingState == TrackingState.Tracking;
                if (bestTracked && !tracked)
                    continue;

                var (longSide, shortSide) = TopSides(box);
                if (longSide < k_MinTableTop.x || shortSide < k_MinTableTop.y)
                    continue;

                var distance = (box.transform.position - head).sqrMagnitude;
                if (distance > k_MaxTableDistance * k_MaxTableDistance)
                    continue;

                // Biggest first: the nearest "table" is often a side table you are standing by.
                var area = longSide * shortSide;
                if ((tracked && !bestTracked) || area > bestArea || (Mathf.Approximately(area, bestArea) && distance < bestDistance))
                {
                    bestTracked = tracked;
                    best = box;
                    bestArea = area;
                    bestDistance = distance;
                    topSize = new Vector2(longSide, shortSide);
                }
            }

            if (best == null)
                return false;

            var t = best.transform;
            var size = best.size;
            var halfHeight = 0.5f * (Mathf.Abs(t.right.y) * size.x + Mathf.Abs(t.up.y) * size.y + Mathf.Abs(t.forward.y) * size.z);
            var top = t.position + Vector3.up * halfHeight;
            pose = new Pose(top, AlignToTable(t, size, top, head));
            return true;
        }

        readonly System.Collections.Generic.List<ScannedTable> m_SourceTables = new();

        /// <summary>Même choix que pour les boîtes AR Foundation (la plus grande à portée), sur les tables de la source.</summary>
        bool TryFindSourceTableTop(Vector3 head, out Pose pose, out Vector2 topSize)
        {
            pose = default;
            topSize = default;
            PlateRoomScan.ReadTables(null, m_SourceTables);
            m_SourceTables.RemoveAll(t => t.LongSide < k_MinTableTop.x || t.ShortSide < k_MinTableTop.y);
            if (!TableGeometry.BiggestInReach(m_SourceTables, head.x, head.z, k_MaxTableDistance, out var table))
                return false;

            var top = new Vector3((float)table.X, (float)table.TopY, (float)table.Z);
            var yaw = (float)table.Yaw * Mathf.Deg2Rad;
            var dirA = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            var dirB = new Vector3(dirA.z, 0f, -dirA.x);
            var longDir = table.SizeA >= table.SizeB ? dirA : dirB;
            var shortDir = table.SizeA >= table.SizeB ? dirB : dirA;
            var away = Vector3.ProjectOnPlane(top - head, Vector3.up);

            var forward = table.LongSide < table.ShortSide * k_SquareRatio
                ? (Mathf.Abs(Vector3.Dot(longDir, away)) >= Mathf.Abs(Vector3.Dot(shortDir, away)) ? longDir : shortDir)
                : shortDir;
            if (Vector3.Dot(forward, away) < 0f)
                forward = -forward;

            topSize = new Vector2((float)table.LongSide, (float)table.ShortSide);
            pose = new Pose(top, Quaternion.LookRotation(forward, Vector3.up));
            return true;
        }

        static (float, float) TopSides(ARBoundingBox box)
        {
            var axes = FlatAxes(box.transform, box.size);
            return (Mathf.Max(axes[0].length, axes[1].length), Mathf.Min(axes[0].length, axes[1].length));
        }

        /// <summary>The box's axes sorted flattest first; the last one is the height.</summary>
        static (Vector3 dir, float length)[] FlatAxes(Transform t, Vector3 size)
        {
            var axes = new[] { (dir: t.right, length: size.x), (dir: t.up, length: size.y), (dir: t.forward, length: size.z) };
            System.Array.Sort(axes, (a, b) => Mathf.Abs(a.dir.y).CompareTo(Mathf.Abs(b.dir.y)));
            return axes;
        }

        /// <summary>
        /// Board long side (its X, 2.6 m) along the table's long side, forward across it and away from
        /// the player so seat 0 (-Z) is on their side. Near-square table: the axis facing the player.
        /// </summary>
        static Quaternion AlignToTable(Transform box, Vector3 size, Vector3 top, Vector3 head)
        {
            var axes = FlatAxes(box, size);
            var longSide = axes[0].length >= axes[1].length ? axes[0] : axes[1];
            var shortSide = axes[0].length >= axes[1].length ? axes[1] : axes[0];

            var away = Vector3.ProjectOnPlane(top - head, Vector3.up);
            var longDir = Vector3.ProjectOnPlane(longSide.dir, Vector3.up).normalized;
            var shortDir = Vector3.ProjectOnPlane(shortSide.dir, Vector3.up).normalized;

            var forward = longSide.length < shortSide.length * k_SquareRatio
                ? (Mathf.Abs(Vector3.Dot(longDir, away)) >= Mathf.Abs(Vector3.Dot(shortDir, away)) ? longDir : shortDir)
                : shortDir;

            if (Vector3.Dot(forward, away) < 0f)
                forward = -forward;
            return Quaternion.LookRotation(forward, Vector3.up);
        }

        Transform Head()
        {
            var origin = FindAnyObjectByType<XROrigin>();
            return origin != null && origin.Camera != null ? origin.Camera.transform
                : Camera.main != null ? Camera.main.transform : null;
        }
    }
}
