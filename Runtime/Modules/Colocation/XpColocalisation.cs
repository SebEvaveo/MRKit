using System;
using Evaveo.MRKit.Table;

namespace Evaveo.MRKit.Colocation
{
    /// <summary>Pure helpers of the colocalisation step (same thresholds as ExperisBootstrap).</summary>
    public static class XpColocalisation
    {
        /// <summary>True when the host's new reading differs enough from the published one to publish it again.</summary>
        public static bool ReferenceChanged(TableReference published, TableReference next)
        {
            if (published == null)
                return true;
            if (Math.Abs(published.LongSide - next.LongSide) > 0.02 || Math.Abs(published.ShortSide - next.ShortSide) > 0.02)
                return true;
            for (var i = 0; i < 4; i++)
            {
                if ((published.WallDistances[i] < 0) != (next.WallDistances[i] < 0) ||
                    Math.Abs(published.WallDistances[i] - next.WallDistances[i]) > 0.03)
                    return true;
            }
            if ((published.Room?.Count ?? 0) != (next.Room?.Count ?? 0))
                return true;
            if (double.IsNaN(published.GridOffset) != double.IsNaN(next.GridOffset) ||
                (!double.IsNaN(next.GridOffset) && Math.Abs(published.GridOffset - next.GridOffset) > 0.3))
                return true;
            return Math.Abs(published.BoardHeight - next.BoardHeight) > 1e-4;
        }

        /// <summary>How many of the four directions of the reference see a wall (0 for none).</summary>
        public static int WallCount(TableReference reference)
        {
            if (reference == null)
                return 0;
            var count = 0;
            foreach (var d in reference.WallDistances)
            {
                if (d >= 0)
                    count++;
            }
            return count;
        }

        /// <summary>What the reference holds to match on: the four wall directions, plus every wall and box of the room.</summary>
        public static int FeatureCount(TableReference reference) =>
            reference == null ? 0 : WallCount(reference) + (reference.Room?.Count ?? 0);
    }
}
