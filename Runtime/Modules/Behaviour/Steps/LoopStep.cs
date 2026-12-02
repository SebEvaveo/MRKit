using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class LoopStep : BehaviourStep
    {
        [Tooltip("Step to go back to.")]
        public StepLink To = 0;

        public LoopStep() { }
        public LoopStep(int to) { To = to; }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (To.Index < 0)
                return StepStatus.Failed;
            unit.JumpTo = To;
            unit.Carry = deltaTime;   // Instant step: pass the time on.
            return StepStatus.Done;
        }

        public override string Describe() => $"Boucler → étape {To}";
    }
}
