using System.Collections.Generic;
using Evaveo.MRKit.Core;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.VR;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Hands;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Vérifie la hauteur de la table sur la vraie : une main posée à plat, suivie dans le même repère que l'image, dit où
    /// est le dessus, quels que soient le sol du casque et le scan (<see cref="TableHeights"/>). Active tant que
    /// <see cref="Needed"/> ; les deux mains sont lues, la première posée suffit.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class TableHeightCheck : MonoBehaviour, ITableHeightCheck
    {
        static readonly XRHandJointID[] k_Tips =
            { XRHandJointID.IndexTip, XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip };
        static readonly List<XRHandSubsystem> s_Subsystems = new();

        readonly List<ScannedTable> m_Tables = new();
        readonly List<double> m_Heights = new();
        readonly HandHeightProbe[] m_Probes = { new(), new() };
        TableHeightSettings m_Settings;
        XRHandSubsystem m_Hands;
        XROrigin m_Origin;
        ARBoundingBoxManager m_Boxes;
        float m_NextRead;
        bool m_Found;
        ScannedTable m_Table;

        TablePlacement m_Placement;
        const float k_Reach = 4f;

        /// <summary>
        /// On a scanned table whose height was not checked since the launch. Only on a headset whose scan has its own source
        /// (PICO): AR Foundation gives the boxes in the app's own space.
        /// </summary>
        public bool Needed => m_Settings.Ask && !TableHeights.Verified && !VrMode.Active && RoomSources.Current != null &&
                              m_Placement != null && m_Placement.Current == TablePlacement.Source.Table;

        public void Bind(TablePlacement placement) => m_Placement = placement;

        public void Skip()
        {
            if (!Needed)
                return;
            MRKitLog.Info("table height: check skipped, scanned height kept");
            TableHeights.Confirm(0f);
        }

        void OnEnable() => TableHeights.Changed += OnHeightChanged;

        void OnDisable() => TableHeights.Changed -= OnHeightChanged;

        /// <summary>The board on its local placement goes to the measured height at once (a shared board: ColocationRunner).</summary>
        void OnHeightChanged()
        {
            if (m_Placement != null && m_Placement.Current == TablePlacement.Source.Table && !m_Placement.Released)
                m_Placement.PlaceOnTable();
        }

        void Update()
        {
            if (Needed)
                Tick(k_Reach);
        }

        public float Progress => Mathf.Max(m_Probes[0].Progress, m_Probes[1].Progress);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Launch() => TableHeights.Reset();

        void Awake()
        {
            m_Settings = Resources.Load<TableHeightSettings>("TableHeightSettings");
            if (m_Settings == null)
                m_Settings = ScriptableObject.CreateInstance<TableHeightSettings>();
            foreach (var p in m_Probes)
            {
                p.TipRadius = m_Settings.TipRadius;
                p.MaxSpread = m_Settings.MaxSpread;
                p.StillHeight = m_Settings.StillHeight;
                p.StillSlide = m_Settings.StillSlide;
                p.HoldNear = m_Settings.HoldNear;
                p.HoldFar = m_Settings.HoldFar;
                p.Near = m_Settings.Near;
                p.MaxOff = m_Settings.MaxOff;
            }
        }

        void Restart()
        {
            foreach (var p in m_Probes)
                p.Restart();
        }

        /// <summary>One frame of the check, called while the height is not known.</summary>
        void Tick(float reach)
        {
            var head = Camera.main;
            if (head == null)
                return;
            if (Time.time >= m_NextRead)
            {
                m_NextRead = Time.time + 0.3f;
                if (m_Boxes == null)
                    m_Boxes = FindAnyObjectByType<ARBoundingBoxManager>();
                PlateRoomScan.ReadTables(m_Boxes, m_Tables);
                m_Found = PlateRoomScan.TryBiggestInReach(m_Tables, head.transform.position, reach, out m_Table);
                m_Heights.Clear();
                m_Heights.Add(m_Table.TopY);
                if (RoomSources.Current is { } source && Mathf.Abs(source.AlternateHeight) > 0.01f)
                    m_Heights.Add(m_Table.TopY + source.AlternateHeight);
            }
            if (m_Hands == null || !m_Hands.running)
            {
                SubsystemManager.GetSubsystems(s_Subsystems);
                m_Hands = s_Subsystems.Find(s => s.running);
            }
            if (m_Origin == null)
                m_Origin = FindAnyObjectByType<XROrigin>();
            if (!m_Found || m_Hands == null || m_Origin == null)
            {
                Restart();
                return;
            }
            // Hand joints and camera live in the same space: under the camera's parent.
            var space = m_Origin.CameraFloorOffsetObject != null ? m_Origin.CameraFloorOffsetObject.transform : m_Origin.transform;
            for (var i = 0; i < 2; i++)
            {
                if (!TrySample(i == 0 ? m_Hands.leftHand : m_Hands.rightHand, space, out var sample))
                {
                    m_Probes[i].Restart();
                    continue;
                }
                if (!m_Probes[i].Observe(sample, m_Table, m_Heights, Time.unscaledDeltaTime, out var top))
                    continue;
                var offset = (float)(top - m_Table.TopY);
                Restart();
                MRKitLog.Ok($"table height: hand on the table at y {top:F3}, scan said {m_Table.TopY:F3}: heights moved by {offset:+0.000;-0.000} m");
                TableHeights.Confirm(TableHeights.Offset + offset);
                return;
            }
        }

        bool TrySample(XRHand hand, Transform space, out HandSample sample)
        {
            sample = default;
            if (!hand.isTracked || !hand.GetJoint(XRHandJointID.Palm).TryGetPose(out var palm))
                return false;
            float min = float.MaxValue, max = float.MinValue, sum = 0f;
            foreach (var id in k_Tips)
            {
                if (!hand.GetJoint(id).TryGetPose(out var tip))
                    return false;
                var y = space.TransformPoint(tip.position).y;
                min = Mathf.Min(min, y);
                max = Mathf.Max(max, y);
                sum += y;
            }
            var at = space.TransformPoint(palm.position);
            sample = new HandSample
            {
                X = at.x,
                Z = at.z,
                TipsY = sum / k_Tips.Length,
                Spread = max - min,
                // The palm joint's up is normal to the palm; its sign is left to the runtime's convention.
                PalmDown = Mathf.Abs(Vector3.Dot(space.rotation * palm.rotation * Vector3.up, Vector3.up)) >= m_Settings.PalmDown,
            };
            return true;
        }
    }
}
