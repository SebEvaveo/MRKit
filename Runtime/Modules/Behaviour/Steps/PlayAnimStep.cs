using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class PlayAnimStep : BehaviourStep
    {
        [Tooltip("Animator trigger. Missing on the unit's Animator = ignored (one warning), the step still lasts Seconds.")]
        public string Trigger;

        [Min(0f)] public float Seconds = 1f;

        public override void Enter(UnitContext unit)
        {
            unit.StopMoving();
            unit.AnimTrigger = Trigger;
        }

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (unit.StepTime < Seconds)
                return StepStatus.Running;
            unit.Carry = unit.StepTime - Seconds;
            return StepStatus.Done;
        }

        public override string Describe() => $"Anim '{Trigger}' {Seconds:0.#} s";
    }
}
