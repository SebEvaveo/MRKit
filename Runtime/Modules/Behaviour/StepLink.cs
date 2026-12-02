using System;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// A reference to another step of the same profile (Loop, IfHas, OnFail, RandomBranch).
    /// A struct rather than a bare int so the profile editor can show it as a step picker and
    /// renumber it when steps are moved or deleted. -1 = none.
    /// Careful: <c>default(StepLink)</c> is step 0, not none, so every StepLink field must have an
    /// explicit initializer (<see cref="None"/> for "no link").
    /// </summary>
    [Serializable]
    public struct StepLink
    {
        public static readonly StepLink None = new(-1);

        public int Index;

        public StepLink(int index) { Index = index; }

        public static implicit operator StepLink(int index) => new(index);
        public static implicit operator int(StepLink link) => link.Index;

        public override string ToString() => Index < 0 ? "—" : Index.ToString();
    }
}
