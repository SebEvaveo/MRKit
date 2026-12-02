using System;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// One step of a <see cref="BehaviourProfile"/>. Holds only its settings: all run-time state
    /// lives in <see cref="UnitContext"/>, because one profile asset drives many units.
    /// </summary>
    [Serializable]
    public abstract class BehaviourStep
    {
        [Tooltip("Seconds before the step counts as failed. 0 = no limit.")]
        [Min(0f)]
        public float Timeout;

        [Tooltip("Step to jump to on failure (timeout, unreachable target, missing item). None = stop the unit.")]
        public StepLink OnFail = StepLink.None;

        /// <summary>Called once per entry. <see cref="UnitContext.Rng"/> is already seeded.</summary>
        public virtual void Enter(UnitContext unit) { }

        public abstract StepStatus Tick(UnitContext unit, float deltaTime);

        public virtual void Exit(UnitContext unit) { }

        /// <summary>As an interrupt: should this step take over right now? Default: never.</summary>
        public virtual bool WantsInterrupt(UnitContext unit) => false;

        /// <summary>Line shown in the profile editor.</summary>
        public virtual string Describe() => StepName(GetType());

        /// <summary>Type name minus its "Step" suffix (only the suffix).</summary>
        public static string StepName(Type type)
        {
            var n = type.Name;
            return n.EndsWith("Step") && n.Length > 4 ? n.Substring(0, n.Length - 4) : n;
        }
    }
}
