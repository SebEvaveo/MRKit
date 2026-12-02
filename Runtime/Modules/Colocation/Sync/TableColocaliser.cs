using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// What the teacher headset sends so a student headset can find the same table, the same way
    /// round, in its own scan: the size of the top, its distances to the walls in the teacher's
    /// table frame, and where the teacher put the board in that frame.
    /// </summary>
    public sealed class TableReference
    {
        public int Revision;
        public double LongSide;
        public double ShortSide;

        /// <summary>Distances to the walls along +X, -X, +Z, -Z of the teacher's table frame; negative = no wall.</summary>
        public double[] WallDistances = { -1, -1, -1, -1 };

        /// <summary>Heading of the teacher's table frame relative to the wall grid, in degrees; NaN without walls.</summary>
        public double GridOffset = double.NaN;

        /// <summary>The board in the teacher's table frame (on the table plane).</summary>
        public Pose2 Board = Pose2.Identity;

        /// <summary>Board height above the table top, in metres.</summary>
        public double BoardHeight;

        /// <summary>The teacher's whole scan (walls and boxes) in the teacher's table frame; null from an older host.</summary>
        public RoomSignature Room;

        public TableReference Clone()
        {
            var copy = (TableReference)MemberwiseClone();
            copy.WallDistances = (double[])WallDistances.Clone();
            copy.Room = Room?.Clone();
            return copy;
        }
    }

    public enum ColocalisationStatus
    {
        /// <summary>No reference yet, or nothing scanned to compare with.</summary>
        Waiting = 0,

        /// <summary>One table, one heading: the board can be shown.</summary>
        Resolved = 1,

        /// <summary>Two readings match about as well: the board stays hidden (never guess a heading).</summary>
        Ambiguous = 2,

        /// <summary>No scanned table matches the teacher's (size, or position against the walls).</summary>
        NoMatch = 3,

        /// <summary>Too few walls in the scan to tell the headings apart.</summary>
        NotEnoughWalls = 4,
    }

    public struct ColocalisationResult
    {
        public ColocalisationStatus Status;

        /// <summary>The table frame matching the teacher's one, in this headset's world space.</summary>
        public Pose2 Frame;

        /// <summary>The board in this headset's world space.</summary>
        public Pose2 Board;

        /// <summary>Height of the board, in this headset's world space.</summary>
        public double BoardY;

        /// <summary>The scanned table the frame sits on (when a reading was scored).</summary>
        public ScannedTable Table;

        /// <summary>Mean wall-distance disagreement of the chosen reading, in metres.</summary>
        public double Error;

        /// <summary>How much worse the second-best reading is, in metres (infinite when there is none).</summary>
        public double Margin;

        /// <summary>What the match saw (costs, feature counts, wall fit), for the logs.</summary>
        public string Detail;

        public override string ToString() =>
            $"{Status} frame {Frame} err {Error:0.000} m margin {Margin:0.000} m{(Detail != null ? " | " + Detail : "")}";
    }

    /// <summary>
    /// Finds the teacher's table frame in another headset's scan, with no shared anchor and no cloud.
    /// <para>
    /// Every headset scanned the same room, so the same physical table and walls show up in each
    /// scan, each in that headset's own world space. The table box gives the position and the axis;
    /// the distances to the walls give which way round it is, which the box alone cannot (a rectangle
    /// reads the same after a half turn: that is how boards came out reversed). Each candidate reading
    /// of each matching table is scored against the teacher's distances; the best one wins only if it
    /// is good enough and clearly better than the next. Anything else blocks: a hidden board can be
    /// fixed by rescanning, a reversed one silently ruins the session.
    /// </para>
    /// </summary>
    public static class TableColocaliser
    {
        /// <summary>Two tops this close in both sides are the same table (scans differ by a few cm).</summary>
        public const double SizeTolerance = TableGeometry.SizeTolerance;

        /// <summary>A reading worse than this, in mean metres off per wall, is not the teacher's table.</summary>
        public const double MaxError = 0.3;

        /// <summary>The best reading must beat the next one by at least this, in metres, or it is ambiguous.</summary>
        public const double MinMargin = 0.25;

        /// <summary>Cost of a wall seen on one side and not on the other.</summary>
        public const double MissingWallPenalty = 0.6;

        /// <summary>Directions where both sides see a wall, needed to score a reading at all.</summary>
        public const int MinComparedWalls = 2;

        /// <summary>Whole-room match: a reading worse than this (mean metres off) is not the teacher's table.</summary>
        public const double MaxRoomCost = 0.35;

        /// <summary>Whole-room match: the best reading must beat the next by this much, in metres, and by half again.</summary>
        public const double MinRoomMargin = 0.08;
        public const double MinRoomRatio = 1.5;

        /// <summary>
        /// Teacher side: the reference for a table, read in the frame whose +Z points away from the
        /// teacher (the teacher sits on the board's -Z side, like seat 0 of the original board).
        /// </summary>
        public static TableReference BuildReference(ScannedTable table, IReadOnlyList<WallSegment> walls,
            double viewerX, double viewerZ, out Pose2 frame)
        {
            var away = Math.Atan2(table.X - viewerX, table.Z - viewerZ) * 180.0 / Math.PI;
            return BuildReference(table, walls, away, out frame);
        }

        /// <summary>
        /// Teacher side: the reference for a table, read in the frame closest to <paramref name="wantedYaw"/>.
        /// Once the board is up, pass the current frame's yaw: walking round the table must never flip it.
        /// </summary>
        public static TableReference BuildReference(ScannedTable table, IReadOnlyList<WallSegment> walls,
            double wantedYaw, out Pose2 frame)
        {
            var grid = TableGeometry.RoomGridYaw(walls);
            frame = default;
            var best = double.MaxValue;
            foreach (var candidate in TableGeometry.CandidateFrames(table, grid))
            {
                var turn = Math.Abs(Angles.Delta(candidate.Yaw, wantedYaw));
                if (turn < best)
                {
                    best = turn;
                    frame = candidate;
                }
            }

            return new TableReference
            {
                LongSide = table.LongSide,
                ShortSide = table.ShortSide,
                WallDistances = TableGeometry.WallDistances(frame, walls),
                GridOffset = TableGeometry.OffsetFromGrid(frame.Yaw, grid),
            };
        }

        /// <summary>
        /// Teacher side: the reference read in <paramref name="frame"/> exactly (no candidate chosen): the frame the board
        /// is already held in, so the reference can be completed (walls seen later) without moving the board.
        /// </summary>
        public static TableReference ReferenceIn(ScannedTable table, IReadOnlyList<WallSegment> walls, Pose2 frame,
            IReadOnlyList<ScannedTable> boxes = null) => new()
        {
            LongSide = table.LongSide,
            ShortSide = table.ShortSide,
            WallDistances = TableGeometry.WallDistances(frame, walls),
            GridOffset = TableGeometry.OffsetFromGrid(frame.Yaw, TableGeometry.RoomGridYaw(walls)),
            Room = RoomSignature.In(frame, walls, boxes),
        };

        /// <summary>
        /// Any side: finds the reference's table frame in this headset's scan, and the board's pose in it.
        /// On the teacher's own headset it also tells whether the room lets the class tell headings apart.
        /// </summary>
        public static ColocalisationResult Resolve(TableReference reference, IReadOnlyList<ScannedTable> tables,
            IReadOnlyList<WallSegment> walls, IReadOnlyList<ScannedTable> boxes = null)
        {
            var result = new ColocalisationResult { Status = ColocalisationStatus.Waiting, Margin = double.PositiveInfinity };
            if (reference == null || tables == null || tables.Count == 0)
                return result;
            if (reference.Room is { Count: > 0 })
                return ResolveRoom(reference, tables, walls, boxes);

            var grid = TableGeometry.RoomGridYaw(walls);
            var bestError = double.PositiveInfinity;
            var secondError = double.PositiveInfinity;
            var bestFrame = default(Pose2);
            var bestTable = default(ScannedTable);
            var sizeMatched = false;
            var scored = false;

            foreach (var table in tables)
            {
                if (Math.Abs(table.LongSide - reference.LongSide) > SizeTolerance ||
                    Math.Abs(table.ShortSide - reference.ShortSide) > SizeTolerance)
                    continue;
                sizeMatched = true;

                foreach (var frame in TableGeometry.CandidateFrames(table, grid, reference.GridOffset))
                {
                    if (Score(reference.WallDistances, TableGeometry.WallDistances(frame, walls)) is not { } error)
                        continue;
                    scored = true;
                    if (error < bestError)
                    {
                        secondError = bestError;
                        bestError = error;
                        bestFrame = frame;
                        bestTable = table;
                    }
                    else if (error < secondError)
                        secondError = error;
                }
            }

            if (!sizeMatched)
            {
                result.Status = ColocalisationStatus.NoMatch;
                return result;
            }
            if (!scored)
            {
                result.Status = ColocalisationStatus.NotEnoughWalls;
                return result;
            }

            result.Error = bestError;
            result.Margin = secondError - bestError;
            result.Frame = bestFrame;
            result.Board = bestFrame.Compose(reference.Board);
            result.BoardY = bestTable.TopY + reference.BoardHeight;
            result.Table = bestTable;

            if (bestError > MaxError)
                result.Status = ColocalisationStatus.NoMatch;
            else if (result.Margin < MinMargin)
                result.Status = ColocalisationStatus.Ambiguous;
            else
                result.Status = ColocalisationStatus.Resolved;
            return result;
        }

        /// <summary>
        /// The whole-room match: every reading of every table of the right size is scored by laying this headset's scan
        /// over the teacher's (<see cref="RoomSignature.Cost"/>); the winner, if clear, is then fitted on the walls.
        /// </summary>
        static ColocalisationResult ResolveRoom(TableReference reference, IReadOnlyList<ScannedTable> tables,
            IReadOnlyList<WallSegment> walls, IReadOnlyList<ScannedTable> boxes)
        {
            var result = new ColocalisationResult { Status = ColocalisationStatus.Waiting, Margin = double.PositiveInfinity };
            var grid = TableGeometry.RoomGridYaw(walls);
            var bestCost = double.PositiveInfinity;
            var secondCost = double.PositiveInfinity;
            var bestFrame = default(Pose2);
            var bestTable = default(ScannedTable);
            RoomSignature bestSeen = null;
            var sizeMatched = false;

            foreach (var table in tables)
            {
                if (Math.Abs(table.LongSide - reference.LongSide) > SizeTolerance ||
                    Math.Abs(table.ShortSide - reference.ShortSide) > SizeTolerance)
                    continue;
                sizeMatched = true;

                foreach (var frame in TableGeometry.CandidateFrames(table, grid, reference.GridOffset))
                {
                    var seen = RoomSignature.In(frame, walls, boxes);
                    var cost = RoomSignature.Cost(reference.Room, seen);
                    if (cost < bestCost)
                    {
                        secondCost = bestCost;
                        bestCost = cost;
                        bestFrame = frame;
                        bestTable = table;
                        bestSeen = seen;
                    }
                    else if (cost < secondCost)
                        secondCost = cost;
                }
            }

            if (!sizeMatched)
            {
                result.Status = ColocalisationStatus.NoMatch;
                result.Detail = $"no table of {reference.LongSide:0.00} x {reference.ShortSide:0.00} m among {tables.Count}";
                return result;
            }
            if (double.IsInfinity(bestCost) || bestSeen == null || bestSeen.Count == 0)
            {
                result.Status = ColocalisationStatus.NotEnoughWalls;
                result.Detail = "nothing scanned around the table yet";
                return result;
            }

            var frameOut = bestFrame;
            var fit = "no wall fit";
            if (RoomSignature.Refine(reference.Room, bestSeen, out var correction))
            {
                frameOut = bestFrame.Compose(correction);
                fit = $"wall fit {correction}";
            }

            result.Error = bestCost;
            result.Margin = secondCost - bestCost;
            result.Frame = frameOut;
            result.Board = frameOut.Compose(reference.Board);
            result.BoardY = bestTable.TopY + reference.BoardHeight;
            result.Table = bestTable;
            result.Detail = $"room cost {bestCost:0.000} next {secondCost:0.000} m, walls {reference.Room.Walls.Count}/" +
                            $"{bestSeen.Walls.Count} boxes {reference.Room.Boxes.Count}/{bestSeen.Boxes.Count}, {fit}";

            if (bestCost > MaxRoomCost)
                result.Status = ColocalisationStatus.NoMatch;
            else if (result.Margin < MinRoomMargin || secondCost < bestCost * MinRoomRatio)
                result.Status = ColocalisationStatus.Ambiguous;
            else
                result.Status = ColocalisationStatus.Resolved;
            return result;
        }

        /// <summary>Mean disagreement over the directions with a wall on either side; null if too few to judge.</summary>
        static double? Score(double[] expected, double[] measured)
        {
            double sum = 0;
            var directions = 0;
            var compared = 0;
            for (var i = 0; i < 4; i++)
            {
                var a = expected[i] >= 0;
                var b = measured[i] >= 0;
                if (!a && !b)
                    continue;
                directions++;
                if (a && b)
                {
                    compared++;
                    sum += Math.Abs(expected[i] - measured[i]);
                }
                else
                    sum += MissingWallPenalty;
            }
            return compared < MinComparedWalls ? null : sum / directions;
        }
    }
}
