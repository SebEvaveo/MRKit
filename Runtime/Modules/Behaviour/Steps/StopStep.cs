using System;

namespace Evaveo.MRKit.Behaviour
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "GodMode.Behaviour", sourceAssembly: "GodMode.Behaviour")]
    [Serializable]
    public sealed class StopStep : BehaviourStep
    {
        public override StepStatus Tick(UnitContext unit, float deltaTime)
        {
            unit.Stopped = true;
            unit.StopMoving();
            return StepStatus.Running;   // The runner sees Stopped and leaves the unit on this step.
        }

        public override string Describe() => "Stop";
    }
}
