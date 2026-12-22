using Evaveo.MRKit.Table;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Reads this headset's room scan into the flat shapes the colocaliser compares: the scanned
    /// Table boxes (top centre, axes, size) and the wall planes (footprint on the floor).
    /// Nothing is cached: boxes and planes are trackables, the runtime corrects their poses after a
    /// recentre or a wake, and reading them again is what keeps the board right. A frame that must
    /// survive that is held on its table (<see cref="TableLock"/>), never kept as a world pose.
    /// </summary>
    public static class PlateRoomScan
    {
        /// <summary>Tops smaller than this are side tables or stools, never the class table.</summary>
        static readonly Vector2 k_MinTableTop = new(0.6f, 0.4f);

        public static void ReadTables(ARBoundingBoxManager boxes, List<ScannedTable> tables) => Read(boxes, tables, true);

        /// <summary>
        /// Every scanned box, whatever it is (tables, storage, couch, screen…): with the walls, the room's signature that
        /// tells which way round the table is (<see cref="RoomSignature"/>).
        /// </summary>
        public static void ReadFurniture(ARBoundingBoxManager boxes, List<ScannedTable> furniture) => Read(boxes, furniture, false);

        static void Read(ARBoundingBoxManager boxes, List<ScannedTable> tables, bool tablesOnly)
        {
            ReadScan(boxes, tables, tablesOnly);
            // Height measured on the real table (hand laid on it).
            if (TableHeights.Offset == 0f)
                return;
            for (var i = 0; i < tables.Count; i++)
            {
                var t = tables[i];
                t.TopY += TableHeights.Offset;
                tables[i] = t;
            }
        }

        static void ReadScan(ARBoundingBoxManager boxes, List<ScannedTable> tables, bool tablesOnly)
        {
            tables.Clear();
            // Casque sans AR Foundation pour le scan (PICO) : sa source donne déjà les formes plates.
            if (RoomSources.Current is { } source)
            {
                if (tablesOnly)
                {
                    source.ReadTables(tables);
                    tables.RemoveAll(t => t.LongSide < k_MinTableTop.x || t.ShortSide < k_MinTableTop.y);
                }
                else
                    source.ReadFurniture(tables);
                return;
            }
            if (boxes == null)
                return;

            foreach (var box in boxes.trackables)
            {
                // Limited is kept: a table out of view can report it while its pose is still the room's.
                if (box.trackingState == TrackingState.None ||
                    (tablesOnly && (box.classifications & BoundingBoxClassifications.Table) == 0))
                    continue;

                var t = box.transform;
                var size = box.size;
                var axes = new[] { (dir: t.right, length: size.x), (dir: t.up, length: size.y), (dir: t.forward, length: size.z) };

                // The top's two axes are the box's two flattest, kept in the box's own order. Never sorted by flatness:
                // both are level to within a hair, the tilt noise decided which came first, and a wake that moved it
                // swapped them -- Yaw jumped 90 degrees on the very same box and TableLock turned the board with it.
                var vertical = 0;
                for (var i = 1; i < 3; i++)
                    if (Mathf.Abs(axes[i].dir.y) > Mathf.Abs(axes[vertical].dir.y))
                        vertical = i;
                var a0 = axes[vertical == 0 ? 1 : 0];
                var a1 = axes[vertical == 2 ? 1 : 2];
                if (tablesOnly &&
                    (Mathf.Max(a0.length, a1.length) < k_MinTableTop.x || Mathf.Min(a0.length, a1.length) < k_MinTableTop.y))
                    continue;

                var flat = Vector3.ProjectOnPlane(a0.dir, Vector3.up);
                if (flat.sqrMagnitude < 1e-6f)
                    continue;
                var halfHeight = 0.5f * (Mathf.Abs(t.right.y) * size.x + Mathf.Abs(t.up.y) * size.y + Mathf.Abs(t.forward.y) * size.z);

                tables.Add(new ScannedTable
                {
                    X = t.position.x,
                    Z = t.position.z,
                    Yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg,
                    SizeA = a0.length,
                    SizeB = a1.length,
                    TopY = t.position.y + halfHeight,
                    Id1 = box.trackableId.subId1,
                    Id2 = box.trackableId.subId2,
                });
            }
        }

        public static void ReadWalls(ARPlaneManager planes, List<WallSegment> walls)
        {
            walls.Clear();
            if (RoomSources.Current is { } source)
            {
                source.ReadWalls(walls);
                return;
            }
            if (planes == null)
                return;

            foreach (var plane in planes.trackables)
            {
                if ((plane.classifications & PlaneClassifications.WallFace) == 0 || plane.trackingState == TrackingState.None)
                    continue;

                // The plane's normal is its up; its horizontal extent is whichever in-plane axis is flatter.
                var t = plane.transform;
                var alongRight = Mathf.Abs(t.right.y) <= Mathf.Abs(t.forward.y);
                var axis = Vector3.ProjectOnPlane(alongRight ? t.right : t.forward, Vector3.up);
                if (axis.sqrMagnitude < 1e-6f)
                    continue;
                axis.Normalize();
                var half = 0.5f * (alongRight ? plane.size.x : plane.size.y);

                var centre = plane.center;
                var a = centre - axis * half;
                var b = centre + axis * half;
                walls.Add(new WallSegment(a.x, a.z, b.x, b.z));
            }
        }

        /// <summary>The biggest scanned table within <paramref name="reach"/> of the head, if any.</summary>
        public static bool TryBiggestInReach(List<ScannedTable> tables, Vector3 head, float reach, out ScannedTable table) =>
            TableGeometry.BiggestInReach(tables, head.x, head.z, reach, out table);
    }
}
