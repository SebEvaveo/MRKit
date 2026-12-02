using System.Collections.Generic;
using Evaveo.MRKit.Table;

namespace Evaveo.MRKit.Colocation
{
    /// <summary>
    /// Where the shared board goes, the same way for every role: on this headset's own scanned table, turned by the
    /// heading the user gave by pinching two corners of the presenter's edge (<see cref="TableCorners"/>). Everybody
    /// pinches the same physical edge, so every board is the same way round. Nothing is matched against the host and
    /// nothing is re-sent: once placed, the board does not move by itself.
    /// <para>
    /// The heading is kept per table (<see cref="TableHeadingMemory"/>): at the next launch, the same scanned table gives
    /// the board at once. A table not known yet -- or a new scan, which gives new tables -- asks for the corners
    /// (<see cref="NeedsCorners"/>); the board stays hidden meanwhile, never guessed.
    /// </para>
    /// <para>
    /// <see cref="Recheck"/> (wake, recentre, new scan): the board comes back on the very box it was held on
    /// (<see cref="TableLock"/>, same trackable only -- never a same-size guess, which can turn it half round).
    /// </para>
    /// Pure; <c>XpBootstrap</c> reads the scan only when <see cref="NeedsReading"/>, and applies the orders.
    /// </summary>
    public sealed class CornerBoard
    {
        readonly double m_BoardHeight;
        readonly TableHeadingMemory m_Memory;
        TableLock m_Lock;
        bool m_Placed;
        bool m_Recheck;
        bool m_Reorient;

        public CornerBoard(double boardHeight, TableHeadingMemory memory)
        {
            m_BoardHeight = boardHeight;
            m_Memory = memory ?? new TableHeadingMemory();
        }

        public bool IsPlaced => m_Placed;

        /// <summary>A table is found and its heading is unknown: the user must pinch two corners of <see cref="Target"/>.</summary>
        public bool NeedsCorners { get; private set; }

        /// <summary>The table to pinch the corners of (valid while <see cref="NeedsCorners"/>).</summary>
        public ScannedTable Target { get; private set; }

        /// <summary>What this headset shows, held on its table; null when nothing is placed. Kept on a takeover.</summary>
        public TableLock Held => m_Placed ? m_Lock : null;

        public bool NeedsReading => !m_Placed || m_Recheck;

        /// <summary>Wake, recentre or new scan: the world may have moved, the next reading places the board again.</summary>
        public void Recheck() => m_Recheck = true;

        /// <summary>The user wants to give the heading again: the board is hidden and the corners asked.</summary>
        public BoardOrder Reorient()
        {
            m_Placed = false;
            m_Lock = null;
            m_Recheck = false;
            m_Reorient = true;
            return new BoardOrder { Move = BoardMove.HideNow };
        }

        /// <summary>New role. <paramref name="keep"/>: keep showing the board where it was (takeover).</summary>
        public void Reset(TableLock keep = null)
        {
            m_Lock = keep;
            m_Placed = false;
            m_Recheck = false;
            NeedsCorners = false;
        }

        /// <summary>One reading of the scan.</summary>
        public BoardOrder Tick(IReadOnlyList<ScannedTable> tables, double headX, double headZ, double reach)
        {
            if (m_Placed && !m_Recheck)
                return default;

            var wasPlaced = m_Placed;
            m_Recheck = false;
            // Same box (wake, recentre, takeover): back on the same spot of the real table, same heading.
            if (m_Lock != null && m_Lock.TryFollow(tables, out var same, out var kept, sameBoxOnly: true))
                return Place(kept, same.TopY + m_BoardHeight);
            m_Placed = false;
            m_Lock = null;

            if (tables == null || !TableGeometry.BiggestInReach(tables, headX, headZ, reach, out var table))
            {
                NeedsCorners = false;
                return new BoardOrder { Move = wasPlaced ? BoardMove.HideNow : BoardMove.Hide };
            }

            if (!m_Reorient && m_Memory.TryGet(table, out var turn))
                return Oriented(table, turn);

            NeedsCorners = true;
            Target = table;
            return new BoardOrder { Move = wasPlaced ? BoardMove.HideNow : BoardMove.Hide };
        }

        /// <summary>The user pinched two corners of <paramref name="table"/>: kept for the next launch, board placed.</summary>
        public BoardOrder Oriented(ScannedTable table, double turn)
        {
            m_Memory.Set(table, turn);
            m_Reorient = false;
            var frame = TableCorners.Frame(table, turn);
            m_Lock = TableLock.On(table, frame);
            return Place(frame, table.TopY + m_BoardHeight);
        }

        /// <summary>Just after a wake or a recentre: the board back on the very box it is held on, wherever it is now.</summary>
        public BoardOrder Follow(IReadOnlyList<ScannedTable> tables)
        {
            if (!m_Placed || m_Recheck || !m_Lock.TryFollow(tables, out var table, out var frame, sameBoxOnly: true))
                return default;
            return new BoardOrder { Move = BoardMove.Place, Frame = frame, Y = table.TopY + m_BoardHeight };
        }

        BoardOrder Place(Pose2 frame, double y)
        {
            m_Placed = true;
            NeedsCorners = false;
            return new BoardOrder { Move = BoardMove.Place, Frame = frame, Y = y };
        }
    }
}
