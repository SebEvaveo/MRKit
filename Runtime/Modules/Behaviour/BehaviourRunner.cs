using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Runs a profile on a unit. Stateless: everything lives in <see cref="UnitContext"/>.
    /// Several steps may finish in one tick (Loop, IfHas...), capped so a zero-time cycle in a
    /// profile cannot freeze the frame: the rest carries over to the next tick.
    /// </summary>
    public static class BehaviourRunner
    {
        const int k_MaxTransitionsPerTick = 16;   // Safety net against a broken profile, not a tuning value.

        public static void Tick(BehaviourProfile profile, UnitContext unit, float deltaTime)
        {
            if (profile == null || unit.Stopped)
                return;

            if (unit.InterruptIndex < 0)
                for (var k = 0; k < profile.Interrupts.Count; k++)
                {
                    var interrupt = profile.Interrupts[k];
                    if (interrupt == null || !interrupt.WantsInterrupt(unit))
                        continue;
                    if (unit.Rng != null && unit.StepIndex >= 0 && unit.StepIndex < profile.Steps.Count)
                        profile.Steps[unit.StepIndex]?.Exit(unit);
                    unit.InterruptIndex = k;
                    unit.Rng = null;
                    break;
                }

            for (var i = 0; i < k_MaxTransitionsPerTick; i++)
            {
                var steps = profile.Steps;
                var interrupting = unit.InterruptIndex >= 0;
                BehaviourStep step;
                if (interrupting)
                {
                    if (unit.InterruptIndex >= profile.Interrupts.Count || profile.Interrupts[unit.InterruptIndex] == null)
                    {
                        unit.InterruptIndex = -1;
                        unit.Rng = null;
                        continue;
                    }
                    step = profile.Interrupts[unit.InterruptIndex];
                }
                else
                {
                    if (unit.StepIndex < 0 || unit.StepIndex >= steps.Count || steps[unit.StepIndex] == null)
                    {
                        Stop(unit);
                        return;
                    }
                    step = steps[unit.StepIndex];
                }

                if (unit.Rng == null)
                    Enter(step, unit);

                unit.StepTime += deltaTime;
                var status = step.Tick(unit, deltaTime);
                if (unit.Stopped)
                    return;
                if (status == StepStatus.Running && step.Timeout > 0f && unit.StepTime >= step.Timeout)
                {
                    status = StepStatus.Failed;
                    unit.Carry = unit.StepTime - step.Timeout;
                }
                if (status == StepStatus.Running)
                    return;

                step.Exit(unit);
                if (interrupting)
                {
                    // JumpTo / OnFail of an interrupt are ignored: the interrupted step starts again.
                    unit.InterruptIndex = -1;
                    unit.Rng = null;
                    deltaTime = Mathf.Max(0f, unit.Carry);
                    unit.Carry = 0f;
                    continue;
                }

                var next = status == StepStatus.Failed ? step.OnFail.Index
                    : unit.JumpTo >= 0 ? unit.JumpTo
                    : unit.StepIndex + 1;
                if (next < 0)
                {
                    Stop(unit);
                    return;
                }

                unit.StepIndex = next;
                unit.Rng = null;   // Entered on the next iteration.
                deltaTime = Mathf.Max(0f, unit.Carry);   // Leftover time goes to the next step.
                unit.Carry = 0f;
            }
        }

        /// <summary>Restart from a given step (dropped in a zone, respawn...).</summary>
        public static void Restart(BehaviourProfile profile, UnitContext unit, int stepIndex = 0)
        {
            if (profile != null && !unit.Stopped && unit.Rng != null)
            {
                if (unit.InterruptIndex >= 0)
                {
                    if (unit.InterruptIndex < profile.Interrupts.Count)
                        profile.Interrupts[unit.InterruptIndex]?.Exit(unit);
                }
                else if (unit.StepIndex >= 0 && unit.StepIndex < profile.Steps.Count)
                    profile.Steps[unit.StepIndex]?.Exit(unit);
            }

            unit.InterruptIndex = -1;

            unit.SpeedFactor = 1f;
            unit.Carry = 0f;
            unit.StepIndex = stepIndex;
            unit.Stopped = false;
            unit.Rng = null;
            unit.StopMoving();
        }

        static void Enter(BehaviourStep step, UnitContext unit)
        {
            unit.EntryCount++;
            unit.StepTime = 0f;
            unit.StepDuration = 0f;
            unit.JumpTo = -1;
            unit.Rng = new System.Random(unchecked((int)(unit.Seed * 2654435761u) ^ (unit.EntryCount * 40503)));
            unit.LegIndex = 0;
            unit.Origin = unit.Position;
            step.Enter(unit);
        }

        static void Stop(UnitContext unit)
        {
            unit.Stopped = true;
            unit.StopMoving();
        }
    }
}
