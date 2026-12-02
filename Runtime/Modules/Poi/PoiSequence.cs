namespace Evaveo.MRKit.Poi
{
    /// <summary>
    /// Which points of a guided tour are shown: only the first before any is opened, then the previous, the
    /// current and the next of the last one opened. Pure logic; the view shows or hides the points.
    /// </summary>
    public sealed class PoiSequence
    {
        readonly int m_Count;

        public PoiSequence(int count)
        {
            m_Count = count < 0 ? 0 : count;
            Current = -1;
        }

        /// <summary>Last point opened, -1 before any.</summary>
        public int Current { get; private set; }

        /// <summary>Point <paramref name="index"/> was opened. Out of range: ignored.</summary>
        public void Opened(int index)
        {
            if (index >= 0 && index < m_Count)
                Current = index;
        }

        /// <summary>Back to the start: only the first point shown.</summary>
        public void Reset() => Current = -1;

        public bool IsVisible(int index)
        {
            if (index < 0 || index >= m_Count)
                return false;
            if (Current < 0)
                return index == 0;
            var d = index - Current;
            return d >= -1 && d <= 1;
        }
    }
}
