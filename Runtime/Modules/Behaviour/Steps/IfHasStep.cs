using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class IfHasStep : BehaviourStep
    {
        [Tooltip("Item Id (houe, graines...), tool or carried.")]
        public string Item;

        [Tooltip("Step to jump to when the unit does NOT have it. None = go on with the next step anyway.")]
        public StepLink Else = StepLink.None;

        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            if (!unit.World.Has(unit, Item))
                unit.JumpTo = Else;
            unit.Carry = deltaTime;   // Instant step: pass the time on.
            return StepStatus.Done;
        }

        public override string Describe() => $"Si a '{Item}', sinon → étape {Else}";
    }
}
