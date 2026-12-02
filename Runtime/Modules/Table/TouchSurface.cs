using System;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// The real table top, learned from a fingertip (one instance per hand). A scanned table box is off by a few
    /// centimetres; the finger is not: the real table stops it. Heights are in the board's frame (0 = the board's
    /// nominal ground). Pure, tested; the first user was Glade (GladeTools), Scénographie shares it from here.
    /// <para>
    /// Rule: a tip lower than the surface pulls it down at once (pressing on the table). A tip resting a little above it
    /// (within <see cref="LearnBand"/>) lets it creep up at <see cref="Relax"/> m/s, so a board shown under the real
    /// table rises to meet a finger laid flat on it, and a tracking dip under the table is forgotten. A hand hovering
    /// higher teaches nothing. The surface stays within [<see cref="Min"/>, <see cref="Max"/>].
    /// </para>
    /// </summary>
    public sealed class TouchSurface
    {
        public float Relax = 0.006f;
        public float LearnBand = 0.03f;
        public float Min = -0.06f;
        public float Max = 0.04f;

        /// <summary>Learned surface height (board frame, metres). 0 until a finger shows otherwise.</summary>
        public float Height { get; private set; }

        public void Reset() => Height = 0f;

        /// <summary>One frame of a tracked tip over the board (<paramref name="tipHeight"/> in the board frame).</summary>
        public float Observe(float tipHeight, float deltaTime)
        {
            if (float.IsNaN(tipHeight) || float.IsInfinity(tipHeight))
                return Height;
            var dt = Math.Max(0f, deltaTime);
            float next;
            if (tipHeight <= Height)
                next = tipHeight;
            else if (tipHeight - Height <= LearnBand)
                next = Math.Min(Height + Relax * dt, tipHeight);
            else
                next = Height;
            Height = Math.Max(Min, Math.Min(Max, next));
            return Height;
        }

        /// <summary>How high the tip is above the learned surface (negative = pressed into it).</summary>
        public float Contact(float tipHeight) => tipHeight - Height;
    }
}
