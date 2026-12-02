using System.Collections.Generic;
using Evaveo.MRKit.Table;

namespace Evaveo.MRKit.Colocation
{
    public enum BoardMove
    {
        /// <summary>Leave the board as it is.</summary>
        None = 0,

        /// <summary>Put the board on <see cref="BoardOrder.Frame"/> at <see cref="BoardOrder.Y"/> and show it.</summary>
        Place = 1,

        /// <summary>No pose: hide after the placement's grace.</summary>
        Hide = 2,

        /// <summary>No pose and the old one is wrong: hide now.</summary>
        HideNow = 3,
    }

    /// <summary>What <see cref="ColocalisedBoard"/> asks for after one reading of the scan.</summary>
    public struct BoardOrder
    {
        public BoardMove Move;
        public Pose2 Frame;
        public double Y;

        /// <summary>Host: a table reference to publish; null when there is nothing new.</summary>
        public TableReference Publish;

        /// <summary>Participant: a match result to report; null when no match was run.</summary>
        public ColocalisationResult? Report;
    }

    /// <summary>
    /// Where the shared board goes, for both roles. <b>Placed once, then left alone</b>: nothing re-reads the scan
    /// on a timer once the board is up, so nothing makes it drift or turn.
    /// <para>
    /// Host: the board goes on its own table (the frame faces away from the host) and the table reference is
    /// published, with the whole room scan (walls and boxes) in the table frame. The host never aligns on anybody. For
    /// a few seconds after that, walls and boxes read later may complete the reference (published again only with
    /// more); the board does not move.
    /// </para>
    /// <para>
    /// Participant: matches the host's room until it is found (<see cref="TableColocaliser.Resolve"/>), places the
    /// board on the host's frame fitted on the walls, and stops. A new reference from the host means matching again.
    /// No match yet: hidden, and the matching goes on by itself. Joined without a match (the player's choice): the
    /// board on its own table, turned to the player, once -- and the matching still goes on, so it lands on the host's
    /// frame as soon as the scans agree.
    /// </para>
    /// <para>
    /// <see cref="Recheck"/> (wake, recentre, new scan) is the one exception: the world may have moved, so the scan is
    /// read once more. The board is held on its table box (<see cref="TableLock"/>), so it comes back to the same spot
    /// of the real table. Host: on its own table, the reference unchanged. Participant: on the very box it matched
    /// the host's table on -- the host's frame; if that box is gone, it matches the host's reference again.
    /// </para>
    /// Pure; <c>XpBootstrap</c> reads the scan only when <see cref="NeedsReading"/>, and applies the orders.
    /// </summary>
    public sealed class ColocalisedBoard
    {
        readonly double m_BoardHeight;
        readonly double m_SettleSeconds;
        TableLock m_Lock;
        bool m_Placed;
        bool m_Aligned;
        bool m_Recheck;
        double m_SettleUntil = double.NegativeInfinity;
        TableReference m_PlacedOn;   // Participant: the reference the board was placed against.

        /// <param name="boardHeight">Height of the board above the table top, in metres.</param>
        /// <param name="settleSeconds">Host: how long after the placement walls may still complete the reference.</param>
        public ColocalisedBoard(double boardHeight, double settleSeconds)
        {
            m_BoardHeight = boardHeight;
            m_SettleSeconds = settleSeconds;
        }

        public bool IsPlaced => m_Placed;

        /// <summary>Participant: placed on the host's table frame (not merely on its own table).</summary>
        public bool IsAligned => m_Placed && m_Aligned;

        /// <summary>What this headset shows, held on its table; null when nothing is placed. Kept on a takeover.</summary>
        public TableLock Held => m_Placed ? m_Lock : null;

        /// <summary>Wake, recentre or new scan: the world may have moved, the next reading places the board again.</summary>
        public void Recheck() => m_Recheck = true;

        /// <summary>
        /// After a wake or a recentre, once <see cref="Recheck"/> has been read: the board back on the very box it is held
        /// on, wherever the runtime has put that box by now. The room is not put back in one go -- the boxes report
        /// Tracking before Quest has finished relocalising them -- so the recheck reading can catch a box at its old
        /// pose, and the board stayed there, turned. Same box only (never a guess); otherwise nothing.
        /// </summary>
        public BoardOrder Follow(IReadOnlyList<ScannedTable> tables)
        {
            if (!m_Placed || m_Recheck || !m_Lock.TryFollow(tables, out var table, out var frame, sameBoxOnly: true))
                return default;
            return Place(frame, table.TopY + (m_Aligned ? m_PlacedOn.BoardHeight : m_BoardHeight));
        }

        /// <summary>New role. <paramref name="keep"/>: a new host keeps showing the board where it was.</summary>
        public void Reset(TableLock keep = null)
        {
            m_Lock = keep;
            m_Placed = false;
            m_Aligned = false;
            m_Recheck = false;
            m_PlacedOn = null;
            m_SettleUntil = double.NegativeInfinity;
        }

        /// <summary>
        /// Whether the next step needs the scan. False once the board is placed, until <see cref="Recheck"/>, a new
        /// reference (participant) or the end of the settling (host). A participant that joined without the host's
        /// table keeps reading it: it aligns as soon as the host's table is found (it used to stop, and stayed turned).
        /// </summary>
        public bool NeedsReading(bool host, TableReference reference, double now) =>
            !m_Placed || m_Recheck || (host ? now < m_SettleUntil : !m_Aligned || NewReference(reference));

        // ------------------------------------------------------------------------------ host

        public BoardOrder Host(IReadOnlyList<ScannedTable> tables, IReadOnlyList<WallSegment> walls, double headX,
            double headZ, double reach, TableReference published, double now, IReadOnlyList<ScannedTable> boxes = null)
        {
            if (m_Placed && !m_Recheck)
                return Settle(tables, walls, published, now, boxes);

            if (m_Placed)
            {
                m_Recheck = false;
                // Same box: back on the same spot of the real table. The reference is in the table's frame: unchanged.
                if (m_Lock.TryFollow(tables, out var same, out var frame, sameBoxOnly: true))
                    return Place(frame, same.TopY + m_BoardHeight);
                // New scan: the same table (same size, closest), the reference read again from it.
                if (m_Lock.TryFollow(tables, out var again, out frame))
                {
                    var order = Place(frame, again.TopY + m_BoardHeight);
                    order.Publish = ReferenceIfChanged(again, walls, frame, published, boxes);
                    return order;
                }
                m_Placed = false;   // Table gone: hidden until one is found, participants keep the reference.
                return new BoardOrder { Move = BoardMove.HideNow };
            }

            // First placement. Takeover: the frame this headset was showing, exactly.
            m_Recheck = false;
            ScannedTable table;
            Pose2 placed;
            if (m_Lock != null && m_Lock.TryFollow(tables, out table, out placed))
            {
            }
            else if (TableGeometry.BiggestInReach(tables, headX, headZ, reach, out table))
                TableColocaliser.BuildReference(table, walls, headX, headZ, out placed);
            else
                return default;   // No scanned table: nothing to share yet.

            m_Lock = TableLock.On(table, placed);
            m_Placed = true;
            m_SettleUntil = now + m_SettleSeconds;
            var first = Place(placed, table.TopY + m_BoardHeight);
            first.Publish = ReferenceIfChanged(table, walls, placed, published, boxes);
            return first;
        }

        /// <summary>Settling: walls read after the placement complete the reference; the board does not move.</summary>
        BoardOrder Settle(IReadOnlyList<ScannedTable> tables, IReadOnlyList<WallSegment> walls, TableReference published,
            double now, IReadOnlyList<ScannedTable> boxes)
        {
            if (now >= m_SettleUntil || !m_Lock.TryFollow(tables, out var table, out var frame, sameBoxOnly: true))
                return default;
            var more = TableColocaliser.ReferenceIn(table, walls, frame, boxes);
            more.BoardHeight = m_BoardHeight;
            return XpColocalisation.FeatureCount(more) > XpColocalisation.FeatureCount(published)
                ? new BoardOrder { Publish = more }
                : default;
        }

        TableReference ReferenceIfChanged(ScannedTable table, IReadOnlyList<WallSegment> walls, Pose2 frame,
            TableReference published, IReadOnlyList<ScannedTable> boxes)
        {
            var reference = TableColocaliser.ReferenceIn(table, walls, frame, boxes);
            reference.BoardHeight = m_BoardHeight;
            return XpColocalisation.ReferenceChanged(published, reference) ? reference : null;
        }

        // ----------------------------------------------------------------------- participant

        /// <param name="joinUnaligned">The player chose to join without the host's table (board on its own table).</param>
        public BoardOrder Participant(IReadOnlyList<ScannedTable> tables, IReadOnlyList<WallSegment> walls,
            double headX, double headZ, double reach, TableReference reference, bool joinUnaligned,
            IReadOnlyList<ScannedTable> boxes = null)
        {
            var newReference = NewReference(reference);
            // Joined without the host's table: still looking for it at every reading, the board stays put meanwhile.
            var searching = m_Placed && !m_Aligned;
            if (m_Placed && !m_Recheck && !newReference && !searching)
                return default;
            var recheck = m_Recheck;
            m_Recheck = false;

            // Woken, same reference: back on the very box the host's table was found on -- the host's frame.
            if (m_Placed && m_Aligned && !newReference &&
                m_Lock.TryFollow(tables, out var same, out var kept, sameBoxOnly: true))
                return Place(kept, same.TopY + m_PlacedOn.BoardHeight);

            var result = reference == null
                ? new ColocalisationResult { Status = ColocalisationStatus.Waiting }
                : TableColocaliser.Resolve(reference, tables, walls, boxes);
            if (result.Status == ColocalisationStatus.Resolved)
            {
                m_Lock = TableLock.On(result.Table, result.Frame);
                m_Placed = true;
                m_Aligned = true;
                m_PlacedOn = reference;
                var order = Place(result.Frame, result.BoardY);
                order.Report = result;
                return order;
            }

            // On its own table: left alone while it keeps looking; kept there after a wake or a new reference...
            if (m_Placed && !m_Aligned)
            {
                m_PlacedOn = reference;
                if (!recheck && !newReference)
                    return new BoardOrder { Report = result };
                if (m_Lock.TryFollow(tables, out var own, out var ownFrame))
                {
                    var order = Place(ownFrame, own.TopY + m_BoardHeight);
                    order.Report = result;
                    return order;
                }
            }

            // ... or put there once, turned to the player.
            if (joinUnaligned && TableGeometry.BiggestInReach(tables, headX, headZ, reach, out var table))
            {
                TableColocaliser.BuildReference(table, walls, headX, headZ, out var frame);
                m_Lock = TableLock.On(table, frame);
                m_Placed = true;
                m_Aligned = false;
                m_PlacedOn = reference;
                var order = Place(frame, table.TopY + m_BoardHeight);
                order.Report = result;
                return order;
            }

            // Never a guessed board: hidden until the host's table is found.
            var wasPlaced = m_Placed;
            m_Placed = false;
            m_Aligned = false;
            return new BoardOrder
            {
                Move = wasPlaced || recheck || result.Status is ColocalisationStatus.Ambiguous or ColocalisationStatus.NoMatch
                    ? BoardMove.HideNow
                    : BoardMove.Hide,
                Report = result,
            };
        }

        bool NewReference(TableReference reference) =>
            reference != null && m_Placed && !ReferenceEquals(reference, m_PlacedOn);

        static BoardOrder Place(Pose2 frame, double y) => new() { Move = BoardMove.Place, Frame = frame, Y = y };
    }
}
