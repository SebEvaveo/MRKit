using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>A behaviour pattern: an ordered list of steps, shared by every unit of a type.</summary>
    [CreateAssetMenu(menuName = "MRKit/Behaviour Profile", fileName = "BP_New")]
    public sealed class BehaviourProfile : ScriptableObject
    {
        [Tooltip("Dropping the unit in a zone makes it that unit's job zone (humans yes, chickens no).")]
        [SerializeField]
        bool m_Assignable;

        [SerializeReference]
        List<BehaviourStep> m_Steps = new();

        [Tooltip("Checked every tick, in order. The first that wants to (e.g. Flee when a hand comes close) takes over, then the interrupted step starts again. JumpTo / OnFail of an interrupt are ignored.")]
        [SerializeReference]
        List<BehaviourStep> m_Interrupts = new();

        public List<BehaviourStep> Interrupts => m_Interrupts;

        public bool Assignable => m_Assignable;
        public List<BehaviourStep> Steps => m_Steps;
    }
}
