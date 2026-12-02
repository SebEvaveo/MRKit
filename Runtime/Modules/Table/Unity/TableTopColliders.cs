using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// A thin, invisible <see cref="BoxCollider"/> on the top of every scanned table, so the hand lasers stop on the real
    /// table and show where they aim (they went through it: nothing in the room had a collider). No mesh, no visual:
    /// only physics for the rays. Kept in step with the scan (tables added, moved after a wake, removed).
    /// </summary>
    public sealed class TableTopColliders : MonoBehaviour
    {
        [SerializeField, Tooltip("Thickness of the collider under the table top, in metres.")]
        float m_Thickness = 0.02f;

        [SerializeField, Tooltip("Seconds between two readings of the scanned tables.")]
        float m_Interval = 0.5f;

        readonly List<ScannedTable> m_Tables = new();
        readonly Dictionary<(ulong, ulong), BoxCollider> m_Colliders = new();
        readonly HashSet<(ulong, ulong)> m_Seen = new();
        readonly List<(ulong, ulong)> m_Gone = new();
        ARBoundingBoxManager m_Boxes;
        float m_Next;

        void OnDestroy()
        {
            foreach (var box in m_Colliders.Values)
                if (box != null)
                    Destroy(box.gameObject);
            m_Colliders.Clear();
        }

        void Update()
        {
            if (Time.time < m_Next)
                return;
            m_Next = Time.time + m_Interval;
            if (m_Boxes == null)
                m_Boxes = FindAnyObjectByType<ARBoundingBoxManager>();
            if (m_Boxes == null)
                return;

            PlateRoomScan.ReadTables(m_Boxes, m_Tables);
            m_Seen.Clear();
            var index = 0;
            foreach (var table in m_Tables)
            {
                var key = table.HasId ? (table.Id1, table.Id2) : (0ul, (ulong)index);
                index++;
                m_Seen.Add(key);
                if (!m_Colliders.TryGetValue(key, out var box) || box == null)
                {
                    var go = new GameObject("Table top collider");
                    // World pose, no parent: a scaled parent would scale the collider.
                    box = go.AddComponent<BoxCollider>();
                    m_Colliders[key] = box;
                }
                box.transform.SetPositionAndRotation(
                    new Vector3((float)table.X, (float)table.TopY - m_Thickness * 0.5f, (float)table.Z),
                    Quaternion.Euler(0f, (float)table.Yaw, 0f));
                box.size = new Vector3((float)table.SizeB, m_Thickness, (float)table.SizeA);
            }

            m_Gone.Clear();
            foreach (var pair in m_Colliders)
                if (!m_Seen.Contains(pair.Key))
                    m_Gone.Add(pair.Key);
            foreach (var key in m_Gone)
            {
                if (m_Colliders[key] != null)
                    Destroy(m_Colliders[key].gameObject);
                m_Colliders.Remove(key);
            }
        }
    }
}
