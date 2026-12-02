using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Hands;

namespace Evaveo.MRKit.Hands.Tests
{
    /// <summary>
    /// MEASURES the physics hands on real tracking: replays the latest recording of Library/HandRecordings (made from
    /// the headset with GodMode/Mains physiques/Réglage en direct > Enregistrer) into the real PF_PhysicsHands, and
    /// reports in mm how far the physics hand is from the real one. Ignored when there is no recording.
    /// <para>Free pass: following error (filter part, physics part, total), jitter when still, bone length drift.
    /// Table pass: a virtual table 2 cm above the lowest point the real hand reached; how deep the physics hand sinks
    /// into it while the real hand goes through.</para>
    /// </summary>
    public class HandsReplayTests
    {
        const string k_Prefab = "Packages/com.evaveo.mrkit/Runtime/Modules/Hands/Prefabs/PF_PhysicsHands.prefab";
        const float k_TableAbove = 0.02f;

        static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "HandRecordings"));

        sealed class Track
        {
            public readonly List<HandSample> Samples = new();
            int m_Index;

            public HandSample At(float time)
            {
                while (m_Index + 1 < Samples.Count && Samples[m_Index + 1].Time <= time)
                    m_Index++;
                if (Samples.Count == 0 || Samples[m_Index].Time > time || time - Samples[m_Index].Time > 0.1f)
                    return null;   // Before the first sample, or a gap: tracking lost.
                return Samples[m_Index];
            }
        }

        GameObject m_Hands;
        GameObject m_Table;
        float m_TimeScale;

        [SetUp]
        public void SetUp() => m_TimeScale = Time.timeScale;

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = m_TimeScale;
            if (m_Hands != null)
                Object.Destroy(m_Hands);
            if (m_Table != null)
                Object.Destroy(m_Table);
        }

        [UnityTest]
        public IEnumerator Replay_LatestRecording_Report([Values(false, true)] bool table)
        {
            var file = Directory.Exists(Folder)
                ? Directory.GetFiles(Folder, "hands-*.txt").Where(f => !f.Contains(".report."))
                    .OrderBy(File.GetLastWriteTimeUtc).LastOrDefault()
                : null;
            if (file == null)
            {
                Assert.Ignore($"No recording in {Folder}: record one from the headset first.");
                yield break;
            }
            var tracks = new Dictionary<Handedness, Track> { [Handedness.Left] = new(), [Handedness.Right] = new() };
            foreach (var line in File.ReadLines(file))
            {
                if (line.StartsWith("#") || !HandSample.TryParse(line, out var hand, out var sample))
                    continue;
                tracks[hand].Samples.Add(sample);
            }
            var all = tracks.Values.SelectMany(t => t.Samples).ToList();
            Assume.That(all.Count, Is.GreaterThan(10), "recording too short");
            var start = all.Min(s => s.Time);
            var end = all.Max(s => s.Time);

#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(k_Prefab);
#else
            GameObject prefab = null;
#endif
            Assume.That(prefab, Is.Not.Null);

            var tableTop = float.NaN;
            if (table)
            {
                var points = all.Where(s => s.Tracked).SelectMany(s => Enumerable.Range(0, HandSample.Count)
                    .Where(i => s.Has[i]).Select(i => s.Poses[i].position)).ToList();
                tableTop = points.Min(p => p.y) + k_TableAbove;
                var centre = new Vector3(points.Average(p => p.x), tableTop - 0.1f, points.Average(p => p.z));
                m_Table = GameObject.CreatePrimitive(PrimitiveType.Cube);
                m_Table.name = "Replay Table";
                m_Table.transform.SetPositionAndRotation(centre, Quaternion.identity);
                m_Table.transform.localScale = new Vector3(2f, 0.2f, 2f);
            }

            m_Hands = Object.Instantiate(prefab);
            var hands = m_Hands.GetComponent<PhysicsHands>();
            var clock = start;
            hands.Feed = h => tracks[h].At(clock);
            Time.timeScale = 4f;

            var stats = new Stats();
            var previous = new Dictionary<Handedness, Previous>();
            var dt = Time.fixedDeltaTime;
            // Step by step trace of the left hand (CSV next to the recording): what happened, not only how much.
            var trace = new StringBuilder("t;rawPalmY;targetPalmY;bodyPalmY;lowestColliderY;maxLag;phasing;palmVelY\n");
            var c = System.Globalization.CultureInfo.InvariantCulture;
            while (clock <= end)
            {
                yield return new WaitForFixedUpdate();
                foreach (var hand in new[] { hands.Left, hands.Right })
                {
                    if (hand == null || !hand.Visible || !hand.HasJoint(XRHandJointID.Palm))
                        continue;
                    Measure(hand, stats, tableTop, previous, dt);
                    if (hand == hands.Left)
                    {
                        var lowest = float.MaxValue;
                        foreach (var collider in hand.GetComponentsInChildren<Collider>())
                        {
                            if (collider.enabled && !collider.isTrigger)
                                lowest = Mathf.Min(lowest, collider.bounds.min.y);
                        }
                        trace.Append((clock - start).ToString("0.000", c)).Append(';')
                            .Append(hand.RawPose(XRHandJointID.Palm).position.y.ToString("0.0000", c)).Append(';')
                            .Append(hand.TargetPose(XRHandJointID.Palm).position.y.ToString("0.0000", c)).Append(';')
                            .Append(hand.Palm.transform.position.y.ToString("0.0000", c)).Append(';')
                            .Append(lowest.ToString("0.0000", c)).Append(';')
                            .Append(hand.MaxLag().ToString("0.0000", c)).Append(';')
                            .Append(hand.Phasing ? 1 : 0).Append(';')
                            .Append(hand.Palm.linearVelocity.y.ToString("0.000", c)).Append('\n');
                    }
                }
                clock += dt;
            }
            File.WriteAllText(Path.ChangeExtension(file, table ? ".table.trace.csv" : ".free.trace.csv"),
                (table ? $"# tableTop {tableTop.ToString("0.0000", c)}\n" : "") + trace);
            var report = stats.Report(Path.GetFileName(file), table, end - start);
            Debug.Log(report);
            File.WriteAllText(Path.ChangeExtension(file, table ? ".table.report.txt" : ".free.report.txt"), report);
        }

        struct Previous
        {
            public Vector3 Palm;
            public Vector3 Tip;
            public Vector3 PhysicsTip;
            public bool Has;
            public float Still;
        }

        sealed class Stats
        {
            public readonly List<float> Total = new();
            public readonly List<float> Filter = new();
            public readonly List<float> Physics = new();
            public readonly List<float> Tips = new();
            public readonly List<float> TipsFast = new();
            public readonly List<float> StillPhysics = new();
            public readonly List<float> StillRaw = new();
            public readonly List<float> Sink = new();
            public readonly Dictionary<XRHandJointID, (float min, float max)> Lengths = new();
            public int Steps;
            public int PhasingSteps;

            public string Report(string file, bool table, float seconds)
            {
                var text = new StringBuilder();
                text.AppendLine($"[HandsReplay] {file} - {(table ? "TABLE" : "FREE")} pass, {seconds:0.0} s, {Steps} hand-steps");
                Line(text, "Joints, total error (physics vs real)", Total);
                Line(text, "  of which filter (target vs real)", Filter);
                Line(text, "  of which physics (body vs target)", Physics);
                Line(text, "Fingertips (physics vs real)", Tips);
                Line(text, "Fingertips, hand faster than 30 cm/s", TipsFast);
                if (StillRaw.Count > 0)
                    text.AppendLine($"Jitter when still (index tip, per step RMS): real {Rms(StillRaw) * 1000f:0.00} mm, " +
                                    $"physics {Rms(StillPhysics) * 1000f:0.00} mm ({StillRaw.Count} steps)");
                var drift = Lengths.Select(kv => (joint: kv.Key, range: kv.Value.max - kv.Value.min))
                    .OrderByDescending(x => x.range).Take(3);
                text.AppendLine("Bone length drift over the recording (max - min): " +
                                string.Join(", ", drift.Select(d => $"{d.joint} {d.range * 1000f:0.0} mm")));
                if (table)
                    Line(text, "Sinking into the table while the real hand goes through", Sink);
                text.AppendLine($"Phasing (collisions off): {PhasingSteps} hand-steps");
                return text.ToString();
            }

            static void Line(StringBuilder text, string label, List<float> values)
            {
                if (values.Count == 0)
                {
                    text.AppendLine($"{label}: no data");
                    return;
                }
                var sorted = values.OrderBy(v => v).ToList();
                text.AppendLine($"{label}: mean {sorted.Average() * 1000f:0.0} mm, p95 {sorted[(int)(0.95f * (sorted.Count - 1))] * 1000f:0.0} mm, " +
                                $"max {sorted[sorted.Count - 1] * 1000f:0.0} mm");
            }

            static float Rms(List<float> values) => Mathf.Sqrt(values.Sum(v => v * v) / values.Count);
        }

        static readonly XRHandJointID[] s_Tips =
        {
            XRHandJointID.ThumbTip, XRHandJointID.IndexTip, XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip,
        };

        static void Measure(PhysicsHand hand, Stats stats, float tableTop, Dictionary<Handedness, Previous> previous, float dt)
        {
            stats.Steps++;
            if (hand.Phasing)
                stats.PhasingSteps++;
            var rawPalm = hand.RawPose(XRHandJointID.Palm).position;
            foreach (var bone in hand.Bones)
            {
                if (bone.Body == null || !hand.HasJoint(bone.Joint))
                    continue;
                var raw = hand.RawPose(bone.Joint).position;
                var target = hand.TargetPose(bone.Joint).position;
                var body = bone.Body.transform.position;
                stats.Total.Add(Vector3.Distance(body, raw));
                stats.Filter.Add(Vector3.Distance(target, raw));
                stats.Physics.Add(Vector3.Distance(body, target));
                if (hand.HasJoint(bone.Next))
                {
                    var length = Vector3.Distance(hand.RawPose(bone.Next).position, raw);
                    stats.Lengths[bone.Joint] = stats.Lengths.TryGetValue(bone.Joint, out var range)
                        ? (Mathf.Min(range.min, length), Mathf.Max(range.max, length))
                        : (length, length);
                }
            }
            var had = previous.TryGetValue(hand.Handedness, out var last) && last.Has;
            var speed = had ? Vector3.Distance(rawPalm, last.Palm) / dt : 0f;
            foreach (var tip in s_Tips)
            {
                if (!hand.HasJoint(tip) || !hand.TryPhysicsPose(tip, out var pose))
                    continue;
                var error = Vector3.Distance(pose.position, hand.RawPose(tip).position);
                stats.Tips.Add(error);
                if (speed > 0.3f)
                    stats.TipsFast.Add(error);
            }
            var hasIndex = hand.HasJoint(XRHandJointID.IndexTip) && hand.TryPhysicsPose(XRHandJointID.IndexTip, out _);
            var rawTip = hasIndex ? hand.RawPose(XRHandJointID.IndexTip).position : Vector3.zero;
            hand.TryPhysicsPose(XRHandJointID.IndexTip, out var physicsTip);
            // Still = the real palm has barely moved for 0.3 s (not the settling right after a gesture).
            var still = had && speed < 0.015f ? last.Still + dt : 0f;
            if (hasIndex && still >= 0.3f)
            {
                stats.StillRaw.Add(Vector3.Distance(rawTip, last.Tip));
                stats.StillPhysics.Add(Vector3.Distance(physicsTip.position, last.PhysicsTip));
            }
            previous[hand.Handedness] = new Previous
            {
                Palm = rawPalm, Tip = rawTip, PhysicsTip = physicsTip.position, Has = hasIndex, Still = still,
            };

            if (!float.IsNaN(tableTop))
            {
                // Only while the real hand is through the table top: how far below it the physics hand went.
                var realLowest = float.MaxValue;
                foreach (var bone in hand.Bones)
                {
                    if (hand.HasJoint(bone.Joint))
                        realLowest = Mathf.Min(realLowest, hand.RawPose(bone.Joint).position.y);
                }
                if (realLowest < tableTop)
                {
                    var lowest = float.MaxValue;
                    foreach (var collider in hand.GetComponentsInChildren<Collider>())
                    {
                        if (collider.enabled && !collider.isTrigger)
                            lowest = Mathf.Min(lowest, collider.bounds.min.y);
                    }
                    if (lowest < float.MaxValue)
                        stats.Sink.Add(Mathf.Max(0f, tableTop - lowest));
                }
            }
        }
    }
}
