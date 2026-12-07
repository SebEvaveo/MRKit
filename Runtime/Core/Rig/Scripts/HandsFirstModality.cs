using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Inputs;

namespace Evaveo.MRKit.Rig
{
    /// <summary>
    /// A hand the system tracks wins over a controller, side by side. XRI's <see cref="XRInputModalityManager"/> picks
    /// each side's mode from the controller device updated last: with controllers left on the table and still tracked
    /// (PICO « controllers and hands »), it kept switching to the controllers — hands off (no ray, no pinch), and lasers
    /// drawn from wherever the controllers lay (PICO, 2026-12-04 : « les lasers ne sont pas calés sur mes mains »).
    /// <para>
    /// After XRI (late in the frame), while a hand is tracked — or lost for less than <see cref="m_HandGrace"/> — its
    /// hand objects are on and its controller objects off. Otherwise XRI's choice stands: what XRI set while this
    /// component was overriding it is noted and put back. Put it next to the rig's <see cref="XRInputModalityManager"/>.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class HandsFirstModality : MonoBehaviour
    {
        [SerializeField, Tooltip("XRI's modality manager of the rig. Empty = the one on this GameObject.")]
        XRInputModalityManager m_Manager;

        [SerializeField, Range(0f, 2f), Tooltip("Seconds a lost hand keeps its side before the controller may take it (short tracking drops).")]
        float m_HandGrace = 0.4f;

        struct Side
        {
            public bool Forcing;
            public bool XriHand, XriController;   // What XRI wants for this side (noted while forcing).
            public float LastSeen;
        }

        Side m_Left, m_Right;
        XRHandSubsystem m_Hands;
        static readonly List<XRHandSubsystem> s_Subsystems = new();

        void Awake()
        {
            if (m_Manager == null)
                m_Manager = GetComponent<XRInputModalityManager>();
            m_Left.LastSeen = m_Right.LastSeen = float.NegativeInfinity;
        }

        void OnDisable()
        {
            Release(ref m_Left, Hand(true), Controller(true));
            Release(ref m_Right, Hand(false), Controller(false));
        }

        void LateUpdate()
        {
            if (m_Manager == null)
                return;
            if (m_Hands == null || !m_Hands.running)
            {
                SubsystemManager.GetSubsystems(s_Subsystems);
                m_Hands = s_Subsystems.Find(s => s.running);
            }
            Apply(ref m_Left, m_Hands != null && m_Hands.leftHand.isTracked, Hand(true), Controller(true));
            Apply(ref m_Right, m_Hands != null && m_Hands.rightHand.isTracked, Hand(false), Controller(false));
        }

        GameObject Hand(bool left) => m_Manager == null ? null : left ? m_Manager.leftHand : m_Manager.rightHand;
        GameObject Controller(bool left) => m_Manager == null ? null : left ? m_Manager.leftController : m_Manager.rightController;

        void Apply(ref Side side, bool tracked, GameObject hand, GameObject controller)
        {
            if (hand == null)
                return;
            // Anything that is not what this component left is XRI's new choice: noted, to be put back later.
            var handOn = hand.activeSelf;
            var controllerOn = controller != null && controller.activeSelf;
            if (!side.Forcing || !handOn || controllerOn)
            {
                side.XriHand = handOn;
                side.XriController = controllerOn;
            }

            if (tracked)
                side.LastSeen = Time.unscaledTime;
            if (Time.unscaledTime - side.LastSeen <= m_HandGrace)
            {
                side.Forcing = true;
                if (controller != null && controller.activeSelf)
                    controller.SetActive(false);
                if (!hand.activeSelf)
                    hand.SetActive(true);
                return;
            }
            Release(ref side, hand, controller);
        }

        static void Release(ref Side side, GameObject hand, GameObject controller)
        {
            if (!side.Forcing)
                return;
            side.Forcing = false;
            if (hand != null && hand.activeSelf != side.XriHand)
                hand.SetActive(side.XriHand);
            if (controller != null && controller.activeSelf != side.XriController)
                controller.SetActive(side.XriController);
        }
    }
}
