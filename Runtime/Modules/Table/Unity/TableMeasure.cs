using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Le plateau instancié (<see cref="IContentAnchor"/>) et la table scannée sous lui (<see cref="ITablePlacement"/>).
    /// Porté de <c>XpBootstrap.MeasureTable</c> / <c>MeasureTableTop</c>.
    /// </summary>
    public sealed class TableMeasure : ITablePlacement, IContentAnchor
    {
        readonly Func<Transform> m_Board;
        readonly List<ScannedTable> m_FitTables = new List<ScannedTable>();
        ARBoundingBoxManager m_Boxes;

        public TableMeasure(Func<Transform> board)
        {
            m_Board = board ?? throw new ArgumentNullException(nameof(board));
        }

        public Transform Anchor => m_Board();

        /// <summary>The scanned table under the board, along the board's axes (null: no board, or no table under it).</summary>
        public Vector2? Bounds =>
            TryMeasure(out var width, out var depth, out _, out _) ? new Vector2((float)width, (float)depth) : null;

        /// <summary>The scanned table under the board, centre and size in the board's frame.</summary>
        public Rect? Top =>
            TryMeasure(out var width, out var depth, out var right, out var ahead)
                ? new Rect((float)(right - width * 0.5), (float)(ahead - depth * 0.5), (float)width, (float)depth)
                : null;

        bool TryMeasure(out double width, out double depth, out double right, out double ahead)
        {
            width = depth = right = ahead = 0;
            var board = m_Board();
            if (board == null)
                return false;
            if (m_Boxes == null)
                m_Boxes = UnityEngine.Object.FindAnyObjectByType<ARBoundingBoxManager>();
            PlateRoomScan.ReadTables(m_Boxes, m_FitTables);
            var position = board.position;
            var forward = Vector3.ProjectOnPlane(board.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
                return false;
            var yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            return TableFit.TryUnder(m_FitTables, position.x, position.y, position.z, yaw, out width, out depth,
                out right, out ahead);
        }
    }
}
