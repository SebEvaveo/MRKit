using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Net;
using Evaveo.MRKit.Table;
using Evaveo.MRKit.VR;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace Evaveo.MRKit.Colocation
{
    /// <summary>
    /// Plateau partagé du module Colocation (porté de <c>XpBootstrap.Colocalisation</c> et de la partie TableSync de
    /// <c>XpBootstrap.Network</c>) : posé une fois (<see cref="CornerBoard"/>), l'hôte sur sa table, un participant sur
    /// la table de l'hôte retrouvée dans son scan ; coins pincés, suivi de la table après un réveil ou un recentrage.
    /// Ambigu ou introuvable : plateau caché, jamais deviné. Parti seul (<see cref="ColocStep.Unaligned"/>) : le
    /// plateau reste sur le placement local de <see cref="TablePlacement"/>, et la barre d'état le dit.
    /// Les services des modules Placement.Table et Net sont lus au premier <c>Start</c>, après toutes les installations.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class ColocationRunner : MonoBehaviour, ICornerPicking
    {
        const string k_HeadingsKey = "GodMode.Kit.TableHeadings";

        MRContext m_Context;
        ColocStep m_Step;
        ColocationSettings m_Settings;
        Func<string, string> m_Text;

        RoomScan m_Room;
        TablePlacement m_Table;
        SharedTablePlacement m_Placement;
        TablePlacementDriver m_Driver;
        NetSession m_Session;
        TableSync m_TableSync;
        StatusModel m_Status;
        bool m_ShowingUnaligned;

        ARBoundingBoxManager m_Boxes;
        ARPlaneManager m_Planes;
        readonly List<ScannedTable> m_Tables = new List<ScannedTable>();
        readonly List<WallSegment> m_Walls = new List<WallSegment>();
        readonly List<ScannedTable> m_Furniture = new List<ScannedTable>();   // Every scanned box: the room's signature.
        string m_LastMatchLog;
        bool m_Shared;
        CornerBoard m_SharedBoard;   // Placed once; read again only on a wake, a recentre or a new scan.
        TableHeadingMemory m_Headings;
        TableCornerPicker m_Corners;
        ITableHeightCheck m_Height;
        float m_NextScan;
        float m_RecheckAt;
        float m_FollowUntil;
        Pose2 m_LastFrame;
        bool m_Watching;
        readonly List<UnityEngine.XR.XRInputSubsystem> m_Inputs = new List<UnityEngine.XR.XRInputSubsystem>();

        /// <summary>A table is found and its heading unknown: the panel asks for two corners.</summary>
        public bool NeedsCorners => m_SharedBoard != null && m_SharedBoard.NeedsCorners;

        /// <summary>Corners already pinched (0 or 1).</summary>
        public int Picked => m_Corners != null ? m_Corners.Picked : 0;

        public ColocStep Step => m_Step;

        /// <summary>The height is known: the shared board goes to it at once.</summary>
        void OnHeightChanged()
        {
            if (m_Shared)
            {
                m_SharedBoard.Recheck();
                m_NextScan = 0f;
            }
        }

        public void Bind(MRContext context, ColocStep step, ColocationSettings settings, Func<string, string> text)
        {
            m_Context = context;
            m_Step = step;
            m_Settings = settings ?? new ColocationSettings();
            m_Text = text ?? (key => key);
            m_Step.UnalignedChanged += ShowUnaligned;
        }

        /// <summary>Start the corner pinch again (panel button).</summary>
        public void RestartCorners()
        {
            if (m_Corners != null)
                m_Corners.Restart();
        }

        void Start()
        {
            if (m_Context == null)
            {
                Debug.LogError("ColocationRunner: not bound (added without ColocationModule)", this);
                enabled = false;
                return;
            }
            m_Context.TryGet(out m_Room);
            m_Context.TryGet(out m_Table);
            m_Context.TryGet(out m_Placement);
            m_Context.TryGet(out m_Driver);
            if (m_Context.TryGet(out m_Session))
                m_Session.SessionsSwapped += OnSessionsSwapped;
            if (m_Table == null || m_Placement == null)
                Debug.LogError("ColocationRunner: the Placement.Table module is missing (TablePlacement / SharedTablePlacement)", this);

            m_Headings = TableHeadingMemory.Decode(PlayerPrefs.GetString(k_HeadingsKey, ""));
            m_SharedBoard = new CornerBoard(m_Settings.BoardHeight, m_Headings);
            m_Corners = GetOrAdd<TableCornerPicker>();
            m_Corners.Configure(m_Settings.CornerSnap, m_Settings.CornerTarget, m_Settings.CornerTargetScale, m_Settings.CornerColor);
            m_Corners.Done += OnCornersPinched;
            m_Context.TryGet(out m_Height);
            TableHeights.Changed += OnHeightChanged;
            if (!VrMode.Active)
                GetOrAdd<TableTopColliders>();   // The lasers stop on the real table (shared-board XPs).
            WatchWorldMoves(true);
            OnSessionsSwapped();   // A session already running before this Start.
        }

        void OnDestroy()
        {
            if (m_Session != null)
                m_Session.SessionsSwapped -= OnSessionsSwapped;
            if (m_Step != null)
                m_Step.UnalignedChanged -= ShowUnaligned;
            if (m_Corners != null)
                m_Corners.Done -= OnCornersPinched;
            TableHeights.Changed -= OnHeightChanged;
            WatchWorldMoves(false);
        }

        T GetOrAdd<T>() where T : Component
        {
            var found = FindAnyObjectByType<T>();
            return found != null ? found : gameObject.AddComponent<T>();
        }

        void Update()
        {
            TickShared();
            TickPlacementMode();
            TickUnalignedStatus();
        }

        // ------------------------------------------------------------------------- network

        /// <summary>
        /// The session changed (NetSession raises it after RouteExtra, so TableSync chains behind the XP's messages).
        /// Host (takeover included): keeps showing the board where it was. Participant: aligns on the (new) host's
        /// table, from scratch.
        /// </summary>
        void OnSessionsSwapped()
        {
            if (m_Session == null || m_SharedBoard == null)
                return;
            if (m_Session.Host != null)
            {
                m_TableSync = new TableSync(m_Session.Host);   // Takeover: keeps the reference in the seed and its revision.
                m_SharedBoard.Reset(keep: m_SharedBoard.Held);   // What this headset shows now, aligned or not.
            }
            else if (m_Session.Participant != null)
            {
                m_TableSync = new TableSync(m_Session.Participant);
                m_SharedBoard.Reset();
            }
            else
            {
                m_TableSync = null;
                return;
            }
            m_NextScan = 0f;
        }

        // ------------------------------------------------------------------------- shared board

        Transform Board => m_Driver != null ? m_Driver.Board : null;

        /// <summary>
        /// The shared board is placed once (<see cref="ColocalisedBoard"/>): the host on its own table, a participant on
        /// the host's table found in its scan. Once placed the scan is not read again, except after a wake, a recentre
        /// or a new scan, when the world may have moved.
        /// </summary>
        void TickShared()
        {
            if (VrMode.Active || m_TableSync == null || Board == null || m_Table == null || Time.time < m_NextScan)
                return;
            m_NextScan = Time.time + m_Settings.RescanInterval;

            if (m_Room != null && m_Room.IsRecheckingAfterWake)
            {
                if (m_Shared)
                    m_Placement.Lose(immediately: true);   // Poses are stale until the room is found again.
                return;
            }
            if (Time.time < m_RecheckAt)
                return;   // Woken or recentred: the runtime is still putting the room back.

            var host = m_Session.Host != null;
            if (!host && m_Session.Participant == null)
                return;
            // The board in front (no scanned table yet): it stays shown where it is. Taking it for the shared placement
            // hid a participant's board for good. Once TablePlacement puts it on a table (AutoTable), the corners are asked.
            if (!m_Shared && m_Table.Current != TablePlacement.Source.Table)
                return;
            if (m_Height != null && m_Height.Needed)
            {
                m_Corners.End();   // The targets would stand at the wrong height.
                return;
            }
            if (!m_SharedBoard.NeedsReading)
            {
                if (Time.time < m_FollowUntil)
                    FollowTable();
                return;
            }

            ReadScan();
            var head = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            // A participant never shows the board on its local placement -- unless it went on alone (Unaligned).
            if (!host && Choice(host: false).Placement == BoardPlacement.Shared)
                UseSharedPlacement();
            Apply(m_SharedBoard.Tick(m_Tables, head.x, head.z, m_Settings.TableReach));
            if (m_SharedBoard.NeedsCorners)
                m_Corners.Begin(m_SharedBoard.Target);
            else
                m_Corners.End();
        }

        /// <summary>Two corners of the presenter's edge pinched: the heading is kept with this table, the board placed.</summary>
        void OnCornersPinched(ScannedTable table, double turn)
        {
            Apply(m_SharedBoard.Oriented(table, turn));
            PlayerPrefs.SetString(k_HeadingsKey, m_Headings.Encode());
            PlayerPrefs.Save();
        }

        /// <summary>Give the table's heading again (pinch two corners): exit « retry » of the coloc step, or a menu.</summary>
        public void Reorient()
        {
            if (m_SharedBoard == null || m_Session == null || (m_Session.Host == null && m_Session.Participant == null))
                return;
            Debug.Log("ColocationRunner: reorient asked, pinch two corners again");
            Apply(m_SharedBoard.Reorient());
            m_NextScan = 0f;
        }

        void Apply(BoardOrder order)
        {
            if (order.Publish != null && m_TableSync != null)
            {
                m_TableSync.Publish(order.Publish);
                Debug.Log($"ColocationRunner: table reference r{m_TableSync.Reference.Revision} published " +
                          $"({order.Publish.Room?.Walls.Count ?? 0} walls, {order.Publish.Room?.Boxes.Count ?? 0} boxes)");
            }
            if (order.Report is { } result && m_TableSync != null)
            {
                m_TableSync.Report(result);
                m_Step.Reported(result.Status);
                // Each new outcome of the match (and every placement), once: the evidence when a headset does not align.
                var key = $"r{m_TableSync.Reference?.Revision} {result.Status}";
                if (key != m_LastMatchLog || order.Move == BoardMove.Place)
                {
                    m_LastMatchLog = key;
                    Debug.Log($"ColocationRunner: COLOC r{m_TableSync.Reference?.Revision} {result}");
                }
            }
            switch (order.Move)
            {
                case BoardMove.Place:
                    UseSharedPlacement();
                    m_Placement.SetPose(order.Frame, order.Y);
                    m_LastFrame = order.Frame;
                    m_Step.Reported(ColocalisationStatus.Resolved);
                    Debug.Log($"ColocationRunner: board placed {order.Frame}");
                    break;
                case BoardMove.Hide when m_Shared:
                    m_Placement.Lose();
                    break;
                case BoardMove.HideNow when m_Shared:
                    m_Placement.Lose(immediately: true);
                    break;
            }
        }

        /// <summary>Just after a wake or a recentre: the board kept on its box while the runtime is still moving it.</summary>
        void FollowTable()
        {
            ReadScan();
            var order = m_SharedBoard.Follow(m_Tables);
            if (order.Move != BoardMove.Place)
                return;
            var moved = Mathf.Abs((float)Angles.Delta(order.Frame.Yaw, m_LastFrame.Yaw)) > 0.2f ||
                        (order.Frame.X - m_LastFrame.X) * (order.Frame.X - m_LastFrame.X) +
                        (order.Frame.Z - m_LastFrame.Z) * (order.Frame.Z - m_LastFrame.Z) > 0.005 * 0.005;
            m_Placement.SetPose(order.Frame, order.Y);
            if (moved)
                Debug.Log($"ColocationRunner: table box still moving after wake, board follows it {order.Frame}");
            m_LastFrame = order.Frame;
        }

        void ReadScan()
        {
            if (m_Boxes == null)
                m_Boxes = FindAnyObjectByType<ARBoundingBoxManager>();
            if (m_Planes == null)
                m_Planes = FindAnyObjectByType<ARPlaneManager>();
            PlateRoomScan.ReadTables(m_Boxes, m_Tables);
            PlateRoomScan.ReadFurniture(m_Boxes, m_Furniture);
            PlateRoomScan.ReadWalls(m_Planes, m_Walls);
        }

        BoardPlacementChoice Choice(bool host) => BoardPlacementRule.Decide(host, m_Step.Unaligned, m_Step.ShowSharedBoard);

        /// <summary>
        /// Gone on alone (« Continuer seul ») after the shared placement had taken the board: handed back to
        /// <see cref="TablePlacement"/>, shown on this headset's table or in front. The host's table found later
        /// (Resolved) brings it back to the shared placement (<see cref="Apply"/>).
        /// </summary>
        void TickPlacementMode()
        {
            // A participant only: a host keeps its shared placement once posed (hidden while its corners are pinched again).
            if (!m_Shared || m_Session == null || m_Session.Host != null || m_Step == null || Board == null)
                return;
            if (Choice(host: false).Placement == BoardPlacement.Local)
                UseLocalPlacement();
        }

        void UseLocalPlacement()
        {
            m_Shared = false;
            m_Placement.Unbind();
            m_Table.Reclaim();
            Debug.Log($"ColocationRunner: gone on alone, board back on the local placement ({m_Table.Current})");
        }

        /// <summary>The board leaves the local placement for the shared one, hidden until a pose is given.</summary>
        void UseSharedPlacement()
        {
            if (m_Shared)
                return;
            m_Shared = true;
            m_Table.Release();   // Its anchor would otherwise keep pulling the board to the local pose: it shook.
            Board.SetParent(null, true);
            m_Placement.Bind(Board);
        }

        // ------------------------------------------------------------------ unaligned status

        void ShowUnaligned()
        {
            TickPlacementMode();
            TickUnalignedStatus();
        }

        /// <summary>
        /// Gone on alone, once the start-up is over (the status bar no longer shows a step): « not aligned » stays
        /// shown. Aligned again (host's table found): cleared.
        /// </summary>
        void TickUnalignedStatus()
        {
            if (m_Status == null && (m_Context == null || !m_Context.TryGet(out m_Status)))
                return;
            if (m_Step.Unaligned)
            {
                if (!m_ShowingUnaligned && !m_Step.Running && !m_Status.HasMessage)
                {
                    m_ShowingUnaligned = true;
                    m_Status.Show(StatusLevel.Warning, m_Text("kit.coloc.unaligned"), Array.Empty<StepExit>());
                }
                return;
            }
            if (m_ShowingUnaligned)
            {
                m_ShowingUnaligned = false;
                m_Status.Clear();
            }
        }

        // ------------------------------------------------------------- world moves (event driven)

        /// <summary>
        /// The only times a placed board is looked at again: the world moved (wake, recentre) or the room was scanned
        /// again. No timer.
        /// </summary>
        void WatchWorldMoves(bool watch)
        {
            if (watch == m_Watching)
                return;
            m_Watching = watch;
            if (m_Room != null)
            {
                if (watch)
                {
                    m_Room.RoomFoundAfterWake += OnWoken;
                    m_Room.BoxesAddedOrRemoved += OnScanChanged;
                }
                else
                {
                    m_Room.RoomFoundAfterWake -= OnWoken;
                    m_Room.BoxesAddedOrRemoved -= OnScanChanged;
                }
            }
            if (watch)
                SubsystemManager.GetSubsystems(m_Inputs);
            foreach (var input in m_Inputs)
            {
                if (watch)
                    input.trackingOriginUpdated += OnRecentred;
                else
                    input.trackingOriginUpdated -= OnRecentred;
            }
        }

        void OnWoken() => RecheckBoard("wake", hide: true);

        void OnRecentred(UnityEngine.XR.XRInputSubsystem _) => RecheckBoard("recentre", hide: true);

        // A new scan (boxes added or removed), not the pose updates of the same boxes.
        void OnScanChanged() => RecheckBoard("scan changed", hide: false);

        void RecheckBoard(string why, bool hide)
        {
            if (!m_SharedBoard.IsPlaced)
                return;   // Not placed yet: the search is running anyway.
            Debug.Log($"ColocationRunner: {why}, placing the board again on its table");
            m_SharedBoard.Recheck();
            if (hide)
            {
                m_RecheckAt = Time.time + m_Settings.RecheckDelay;
                m_FollowUntil = m_RecheckAt + m_Settings.FollowAfterWake;
                if (m_Shared)
                    m_Placement.Lose(immediately: true);   // At its old world pose it is in the wrong place.
            }
            m_NextScan = 0f;
        }
    }
}
