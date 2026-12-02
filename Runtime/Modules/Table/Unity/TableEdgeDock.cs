using System;
using Evaveo.MRKit.UI;
using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Puts things (button bars…) on the edge of the real table, by itself: on this board's object, it takes the scanned
    /// table top under the board (<see cref="TableTop"/>, e.g. <c>XpContext.TableTop</c>), picks the edge the viewer stands
    /// at, and stands each item on it — a little above the table top so the table never stops the finger, a little past
    /// the edge, turned towards the viewer and tilted like a lectern. Without a scanned table, the board's own footprint
    /// (<see cref="m_FallbackHalfSize"/>) stands in for it. The edge is chosen when the head is first tracked and again
    /// when the table changes (the scan refines); the items are children of the board, so they follow it.
    /// </summary>
    public sealed class TableEdgeDock : MonoBehaviour
    {
        [Serializable]
        public struct Item
        {
            [Tooltip("What is put on the edge (a child of this object).")]
            public Transform Target;
            [Tooltip("Metres along the edge from its middle, to the right as seen by the viewer (negative: left).")]
            public float Along;
        }

        [SerializeField]
        Item[] m_Items = Array.Empty<Item>();

        [Tooltip("Height of the items' centre above the table top, in metres: high enough that the table never stops " +
                 "the finger before a key.")]
        [SerializeField, Range(0f, 0.5f)]
        float m_Lift = 0.12f;

        [Tooltip("How far past the table's edge, in metres (negative: over the table top).")]
        [SerializeField, Range(-0.3f, 0.3f)]
        float m_Outset = 0.02f;

        [Tooltip("Lectern tilt, in degrees (0 = upright, facing the viewer; 90 = lying on the table).")]
        [SerializeField, Range(0f, 90f)]
        float m_Tilt = 20f;

        [Tooltip("No scanned table under the board: half size of the footprint used instead (board metres, x right, " +
                 "y forward).")]
        [SerializeField]
        Vector2 m_FallbackHalfSize = new(0.55f, 0.37f);

        [Tooltip("Keep the items close to the board: on the table's edge facing the viewer, but never more than " +
                 "Board Gap past the board's own edge (a large table would send them far from it), centred on the board.")]
        [SerializeField]
        bool m_StickToBoard = true;

        [Tooltip("The board's footprint, half size in this object's units (x right, y forward).")]
        [SerializeField]
        Vector2 m_BoardHalfSize = new(0.55f, 0.37f);

        [Tooltip("Stick To Board: how far past the board's edge at most, in metres.")]
        [SerializeField, Range(0f, 0.5f)]
        float m_BoardGap = 0.05f;

        [Tooltip("Seconds between two readings of the table (the scan refines over time).")]
        [SerializeField, Min(0.1f)]
        float m_RefreshSeconds = 2f;

        [Tooltip("The table moved or grew by more than this (metres): the items are put again, the edge chosen again.")]
        [SerializeField, Min(0.001f)]
        float m_ChangeThreshold = 0.03f;

        [Tooltip("Seconds without head tracking before the edge is chosen anyway (Editor without a headset).")]
        [SerializeField, Min(0f)]
        float m_TrackingGrace = 3f;

        float m_NextRead;
        bool m_Placed;
        Rect m_Table;
        TableEdgeSpot m_Edge;

        /// <summary>The scanned table top in this board's frame, in metres (x right, y forward), null when none.</summary>
        public Func<Rect?> TableTop { get; set; }

        /// <summary>The edge in use (this object's local frame), valid once <see cref="Placed"/>.</summary>
        public TableEdgeSpot Edge => m_Edge;

        /// <summary>An edge was chosen and the items put on it.</summary>
        public bool Placed => m_Placed;

        /// <summary>Choose the edge again at the next frame (e.g. after the board was put on another table).</summary>
        public void Repick() => m_Placed = false;

        void OnEnable() => m_NextRead = 0f;

        void LateUpdate()
        {
            if (m_Placed && Time.unscaledTime < m_NextRead)
                return;
            m_NextRead = Time.unscaledTime + m_RefreshSeconds;
            var table = ReadTable();
            if (m_Placed && !Changed(table))
                return;
            var camera = XrUiSetup.ResolveCamera();
            if (camera == null || !XrUiSetup.HeadReady(camera, m_TrackingGrace))
            {
                m_NextRead = 0f;   // Try again next frame.
                return;
            }
            var head = transform.InverseTransformPoint(camera.transform.position);
            m_Table = table;
            m_Edge = TableEdge.Facing(table.center.x, table.center.y, table.width, table.height, head.x, head.z);
            if (m_StickToBoard)
            {
                var gap = m_BoardGap / (Math.Abs(m_Edge.OutX) > 0.5 ? Scale.x : Scale.z);
                m_Edge = TableEdge.TowardBoard(m_Edge, m_BoardHalfSize.x, m_BoardHalfSize.y, gap);
            }
            m_Placed = true;
            Apply();
        }

        /// <summary>The table top in this object's local units (the board may be scaled).</summary>
        Rect ReadTable()
        {
            Rect? measured = null;
            try
            {
                measured = TableTop?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
            }
            if (measured is { width: > 0.05f, height: > 0.05f } rect)
            {
                var sx = Scale.x;
                var sz = Scale.z;
                return new Rect(rect.x / sx, rect.y / sz, rect.width / sx, rect.height / sz);
            }
            return new Rect(-m_FallbackHalfSize.x, -m_FallbackHalfSize.y, m_FallbackHalfSize.x * 2f, m_FallbackHalfSize.y * 2f);
        }

        Vector3 Scale
        {
            get
            {
                var s = transform.lossyScale;
                return new Vector3(Mathf.Approximately(s.x, 0f) ? 1f : s.x, Mathf.Approximately(s.y, 0f) ? 1f : s.y,
                    Mathf.Approximately(s.z, 0f) ? 1f : s.z);
            }
        }

        bool Changed(Rect table) =>
            Mathf.Abs(table.xMin - m_Table.xMin) > m_ChangeThreshold || Mathf.Abs(table.xMax - m_Table.xMax) > m_ChangeThreshold ||
            Mathf.Abs(table.yMin - m_Table.yMin) > m_ChangeThreshold || Mathf.Abs(table.yMax - m_Table.yMax) > m_ChangeThreshold;

        void Apply()
        {
            var outward = new Vector3((float)m_Edge.OutX, 0f, (float)m_Edge.OutZ);
            // Facing the viewer (who stands on the outward side), then tilted back like a lectern.
            var rotation = Quaternion.LookRotation(-outward, Vector3.up) * Quaternion.Euler(m_Tilt, 0f, 0f);
            var scale = Scale;
            var sideEdge = Math.Abs(m_Edge.OutX) > 0.5;                    // a left / right edge runs along z
            var flat = sideEdge ? scale.z : scale.x;                       // metres along the edge -> local units
            var across = sideEdge ? scale.x : scale.z;
            foreach (var item in m_Items)
            {
                if (item.Target == null)
                    continue;
                TableEdge.Point(m_Edge, item.Along / flat, m_Outset / across, out var x, out var z);
                item.Target.localPosition = new Vector3((float)x, m_Lift / scale.y, (float)z);
                item.Target.localRotation = rotation;
            }
        }
    }
}
