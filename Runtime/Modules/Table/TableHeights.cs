using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Height of the scanned tables, checked on the real one: the scan and the headset's floor can disagree by tens of
    /// centimetres (PICO, 2026-12-22: board 33 cm under the table). The offset measured by a hand laid on the table is
    /// added to every table read from the scan. Kept for the whole run (Hub, then its XPs), asked again at each launch
    /// and when the floor moves.
    /// </summary>
    public static class TableHeights
    {
        /// <summary>Change of the scan / app floor gap, in metres, above which the measure is no longer trusted.</summary>
        public const float FloorGapTolerance = 0.05f;

        static float s_Gap = float.NaN;

        /// <summary>Metres added to the scanned heights.</summary>
        public static float Offset { get; private set; }

        /// <summary>The height was measured (or the check skipped) since the launch.</summary>
        public static bool Verified { get; private set; }

        public static event Action Changed;

        public static void Confirm(float offset)
        {
            Offset = offset;
            Verified = true;
            Changed?.Invoke();
        }

        public static void Reset()
        {
            Offset = 0f;
            Verified = false;
            s_Gap = float.NaN;
        }

        /// <summary>
        /// Gap between the scanned floor and the app's floor, at each reading. True when it moved: the floor was set
        /// again, the measure is forgotten and has to be done again.
        /// </summary>
        public static bool FloorGap(float gap)
        {
            var moved = !float.IsNaN(s_Gap) && Math.Abs(gap - s_Gap) > FloorGapTolerance;
            if (float.IsNaN(s_Gap) || moved)
                s_Gap = gap;
            if (!moved || !Verified)
                return false;
            Offset = 0f;
            Verified = false;
            return true;
        }
    }

    /// <summary>One frame of a tracked hand, heights in the space of the scanned tables.</summary>
    public struct HandSample
    {
        public double X;
        public double Z;

        /// <summary>Mean height of the four fingertips (joint centres).</summary>
        public double TipsY;

        /// <summary>Highest minus lowest of the four fingertips.</summary>
        public double Spread;

        /// <summary>The palm is level.</summary>
        public bool PalmDown;
    }

    /// <summary>
    /// Finds the real height of a table from a hand laid flat on it: palm down, fingertips level, still for a moment,
    /// above the table's scanned footprint. Close to a height the scan proposes, a short hold is enough; elsewhere a longer
    /// one is asked, so that a hand merely passing over the table gives nothing. Pure, tested.
    /// </summary>
    public sealed class HandHeightProbe
    {
        /// <summary>Fingertip joint centre to the skin under it.</summary>
        public double TipRadius = 0.008;
        public double MaxSpread = 0.03;
        /// <summary>Vertical and horizontal drift allowed while holding.</summary>
        public double StillHeight = 0.01;
        public double StillSlide = 0.03;
        /// <summary>The scanned footprint is widened by this much.</summary>
        public double Margin = 0.1;
        /// <summary>Distance to a proposed height under which the short hold applies.</summary>
        public double Near = 0.08;
        /// <summary>Further than this from every proposed height, it is not the table.</summary>
        public double MaxOff = 0.6;
        public double HoldNear = 1.0;
        public double HoldFar = 2.5;

        double m_Held, m_Sum, m_X, m_Z, m_Y;
        int m_Count;

        /// <summary>0 to 1 while a hand is held; 0 otherwise.</summary>
        public float Progress { get; private set; }

        public void Restart()
        {
            m_Held = m_Sum = 0;
            m_Count = 0;
            Progress = 0f;
        }

        /// <summary>True once, with the height of the real top. <paramref name="heights"/>: tops the scan proposes.</summary>
        public bool Observe(HandSample hand, ScannedTable table, IReadOnlyList<double> heights, double dt, out double top)
        {
            top = 0;
            var y = hand.TipsY - TipRadius;
            var off = double.MaxValue;
            foreach (var h in heights)
                off = Math.Min(off, Math.Abs(y - h));
            if (!hand.PalmDown || hand.Spread > MaxSpread || off > MaxOff || !Over(table, hand.X, hand.Z, Margin))
            {
                Restart();
                return false;
            }
            var dx = hand.X - m_X;
            var dz = hand.Z - m_Z;
            if (m_Count == 0 || Math.Abs(y - m_Y) > StillHeight || dx * dx + dz * dz > StillSlide * StillSlide)
            {
                Restart();
                m_X = hand.X;
                m_Z = hand.Z;
                m_Y = y;
            }
            else
                m_Held += Math.Max(0, dt);
            m_Sum += y;
            m_Count++;
            var hold = off <= Near ? HoldNear : HoldFar;
            Progress = (float)Math.Min(1, m_Held / hold);
            if (m_Held < hold)
                return false;
            top = m_Sum / m_Count;
            Restart();
            return true;
        }

        /// <summary>Is the point above the table's footprint, widened by <paramref name="margin"/>?</summary>
        public static bool Over(ScannedTable t, double x, double z, double margin)
        {
            var a = t.Yaw * Math.PI / 180.0;
            var dx = x - t.X;
            var dz = z - t.Z;
            var along = dx * Math.Sin(a) + dz * Math.Cos(a);
            var across = dx * Math.Cos(a) - dz * Math.Sin(a);
            return Math.Abs(along) <= t.SizeA * 0.5 + margin && Math.Abs(across) <= t.SizeB * 0.5 + margin;
        }
    }
}
