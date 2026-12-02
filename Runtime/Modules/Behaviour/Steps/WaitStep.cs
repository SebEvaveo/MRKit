using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class WaitStep : BehaviourStep
    {
        [Min(0f)] public float MinSeconds = 1f;
        [Min(0f)] public float MaxSeconds = 2f;

        public WaitStep() { }
        public WaitStep(float min, float max) { MinSeconds = min; MaxSeconds = max; }

        public override void Enter(UnitContext unit)
        {
            unit.StopMoving();
            unit.StepDuration = Mathf.Lerp(MinSeconds, MaxSeconds, (float)unit.Rng.NextDouble());
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (unit.StepTime < unit.StepDuration)
                return StepStatus.Running;
            unit.Carry = unit.StepTime - unit.StepDuration;
            return StepStatus.Done;
        }

        public override string Describe() => $"Attendre {MinSeconds:0.#}–{MaxSeconds:0.#} s";
    }
}
