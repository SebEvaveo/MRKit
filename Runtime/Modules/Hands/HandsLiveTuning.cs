using System;
using System.Globalization;
using System.Reflection;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Hands
{
    /// <summary>
    /// Live tuning of the physics hands from the Editor, over the local Wi-Fi, on a headset build: no Quest Link, no
    /// rebuild. The headset hosts a line link (<see cref="LineLinks"/>, from the Net module) (own service and ports, apart from the XP session); the
    /// Editor window <c>GodMode/Mains physiques/Réglage en direct</c> joins it and sends the PF_PhysicsHands prefab
    /// each time it changes: the <see cref="PhysicsHands"/> numbers and every joint (type, locked axes, limits).
    /// Lines: <c>F|field|value</c>, <c>J|path|type|lockX|lockY|lockZ|xLo|xHi|yLo|yHi|zLo|zHi</c>, then <c>A</c> (apply).
    /// </summary>
    [RequireComponent(typeof(PhysicsHands))]
    public sealed class HandsLiveTuning : MonoBehaviour
    {
        public const string Service = "GMHANDS";
        public const int BeaconPort = 47811;
        public const int TcpPort = 47812;

        [Tooltip("Listen for the Editor's live tuning. Off: never (a release build for the public, say).")]
        [SerializeField] bool m_Listen = true;

        ILineLink m_Link;
        PhysicsHands m_Hands;
        bool m_Dirty;

        void OnEnable()
        {
            if (!m_Listen || Application.isEditor)
                return;   // In the Editor the prefab itself is edited: nothing to receive.
            m_Hands = GetComponent<PhysicsHands>();
            try { m_Link = LineLinks.Create(Service, BeaconPort, TcpPort, message => Debug.Log("[HandsLiveTuning] " + message)); }
            catch (System.InvalidOperationException e)
            {
                Debug.Log("[HandsLiveTuning] off: " + e.Message);
                return;
            }
            m_Link.StartHost();
        }

        void OnDisable()
        {
            StopRecording();
            m_Link?.Stop();
            m_Link = null;
        }

        // ------------------------------------------------------------ recording (line R|seconds)

        float m_RecordUntil = -1f;
        int m_RecordedLines;

        /// <summary>Streams the raw tracking, sample by sample, to the Editor: replayed there to MEASURE the hands.</summary>
        void StartRecording(float seconds)
        {
            StopRecording();
            m_RecordUntil = Time.time + seconds;
            m_RecordedLines = 0;
            m_Hands.Sampled += OnSampled;
            m_Link.Send($"H|{Time.fixedDeltaTime.ToString("R", CultureInfo.InvariantCulture)}|{Application.version}");
            Debug.Log($"[HandsLiveTuning] recording {seconds:0} s");
        }

        void StopRecording()
        {
            if (m_RecordUntil < 0f)
                return;
            m_RecordUntil = -1f;
            if (m_Hands != null)
                m_Hands.Sampled -= OnSampled;
            m_Link?.Send($"E|{m_RecordedLines}");
            Debug.Log($"[HandsLiveTuning] recording done, {m_RecordedLines} samples sent");
        }

        void OnSampled(UnityEngine.XR.Hands.Handedness hand, HandSample sample)
        {
            if (m_Link == null)
                return;
            m_Link.Send("S|" + sample.ToLine(hand));
            m_RecordedLines++;
        }

        void Update()
        {
            if (m_Link == null)
                return;
            if (m_RecordUntil >= 0f && Time.time >= m_RecordUntil)
                StopRecording();
            m_Link.Pump();
            while (m_Link.TryReceive(out _, out var line))
            {
                try
                {
                    Apply(line);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[HandsLiveTuning] bad line '{line}': {e.Message}");
                }
            }
        }

        void Apply(string line)
        {
            var parts = line.Split('|');
            switch (parts[0])
            {
                case "R":
                    StartRecording(float.Parse(parts[1], CultureInfo.InvariantCulture));
                    break;
                case "F":
                    SetField(parts[1], parts[2]);
                    m_Dirty = true;
                    break;
                case "J":
                    SetJoint(parts);
                    m_Dirty = true;
                    break;
                case "A":
                    if (!m_Dirty)
                        return;
                    m_Dirty = false;
                    // PhysicsHands.OnEnable re-reads its numbers into both hands (mass, drives, filters).
                    m_Hands.enabled = false;
                    m_Hands.enabled = true;
                    Debug.Log("[HandsLiveTuning] applied");
                    break;
            }
        }

        void SetField(string name, string value)
        {
            var field = typeof(PhysicsHands).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null)
                return;
            var c = CultureInfo.InvariantCulture;
            if (field.FieldType == typeof(float))
                field.SetValue(m_Hands, float.Parse(value, c));
            else if (field.FieldType == typeof(int))
                field.SetValue(m_Hands, int.Parse(value, c));
            else if (field.FieldType == typeof(bool))
                field.SetValue(m_Hands, value == "1");
        }

        void SetJoint(string[] p)
        {
            var target = transform.Find(p[1]);
            if (target == null || !target.TryGetComponent<ArticulationBody>(out var body) || body.isRoot)
                return;
            var c = CultureInfo.InvariantCulture;
            body.jointType = (ArticulationJointType)int.Parse(p[2], c);
            body.twistLock = (ArticulationDofLock)int.Parse(p[3], c);
            body.swingYLock = (ArticulationDofLock)int.Parse(p[4], c);
            body.swingZLock = (ArticulationDofLock)int.Parse(p[5], c);
            body.xDrive = Limits(body.xDrive, p[6], p[7]);
            body.yDrive = Limits(body.yDrive, p[8], p[9]);
            body.zDrive = Limits(body.zDrive, p[10], p[11]);
        }

        static ArticulationDrive Limits(ArticulationDrive drive, string low, string high)
        {
            drive.lowerLimit = float.Parse(low, CultureInfo.InvariantCulture);
            drive.upperLimit = float.Parse(high, CultureInfo.InvariantCulture);
            return drive;
        }
    }
}
