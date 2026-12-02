using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class RandomBranchStep : BehaviourStep
    {
        [Serializable]
        public struct Branch
        {
            public StepLink Step;   // No initializer allowed in a struct: a new Branch points at step 0 until edited.
            [Min(0f)] public float Weight;
        }

        public List<Branch> Branches = new();

        /// <summary>
        /// Weighted pick (branches with Weight <= 0 are ignored). Returns the picked branch's step: -1 when that
        /// branch is None ("continue with the next step") and also when nothing is pickable;
        /// <see cref="Tick"/> tells the two apart by checking for a positive weight first.
        /// </summary>
        public int Pick(System.Random rng)
        {
            var total = 0f;
            foreach (var b in Branches)
                if (b.Weight > 0f)
                    total += b.Weight;
            if (total <= 0f)
                return -1;

            var roll = (float)rng.NextDouble() * total;
            var last = -1;
            foreach (var b in Branches)
            {
                if (b.Weight <= 0f)
                    continue;
                last = b.Step;
                roll -= b.Weight;
                if (roll < 0f)
                    return b.Step;
            }
            return last;
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            var pickable = false;
            foreach (var b in Branches)
                if (b.Weight > 0f)
                    pickable = true;
            if (!pickable)
                return StepStatus.Failed;   // Empty or all zero weight.

            // A positive-weight branch whose Step is None means "continue": JumpTo stays -1.
            var pick = Pick(unit.Rng);
            unit.JumpTo = pick < 0 ? -1 : pick;
            unit.Carry = deltaTime;   // Instant step: pass the time on.
            return StepStatus.Done;
        }

        public override string Describe() => $"Aléatoire ({Branches.Count} branches)";
    }
}
