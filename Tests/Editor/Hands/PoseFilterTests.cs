using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Hands.Tests
{
    public class PoseFilterTests
    {
        const float k_Dt = 1f / 72f;

        [Test]
        public void StillHand_JitterIsDamped()
        {
            Random.InitState(1);
            var filter = new PoseFilter();
            float rawPos = 0f, pos = 0f, rawRot = 0f, rot = 0f;
            for (var i = 0; i < 300; i++)
            {
                var raw = new Pose(Random.insideUnitSphere * 0.0015f, Quaternion.Euler(Random.insideUnitSphere * 3f));
                var p = filter.Step(raw, k_Dt);
                if (i < 50)
                    continue;
                rawPos += raw.position.sqrMagnitude;
                pos += p.position.sqrMagnitude;
                rawRot += Mathf.Pow(Quaternion.Angle(Quaternion.identity, raw.rotation), 2f);
                rot += Mathf.Pow(Quaternion.Angle(Quaternion.identity, p.rotation), 2f);
            }
            // RMS ratios: the jitter left after the filter, against the raw one.
            Assert.That(Mathf.Sqrt(pos / rawPos), Is.LessThan(0.4f), "position jitter damped");
            Assert.That(Mathf.Sqrt(rot / rawRot), Is.LessThan(0.4f), "rotation jitter damped");
        }

        [Test]
        public void FastMove_FollowsWithLittleLag()
        {
            var filter = new PoseFilter();
            var lag = 0f;
            for (var i = 0; i < 72; i++)
            {
                var raw = new Pose(new Vector3(i * k_Dt * 1f, 0f, 0f), Quaternion.identity);   // 1 m/s
                lag = (raw.position - filter.Step(raw, k_Dt).position).magnitude;
            }
            Assert.That(lag, Is.LessThan(0.01f), $"lags {lag * 1000f:0.0} mm at 1 m/s");
        }

        [Test]
        public void Reset_TakesTheNextSampleAsIs()
        {
            var filter = new PoseFilter();
            filter.Step(new Pose(Vector3.zero, Quaternion.identity), k_Dt);
            filter.Reset();
            var far = new Pose(Vector3.one, Quaternion.Euler(0f, 90f, 0f));
            var p = filter.Step(far, k_Dt);
            Assert.That(p.position, Is.EqualTo(far.position));
            Assert.That(Quaternion.Angle(p.rotation, far.rotation), Is.LessThan(0.01f));
        }
    }
}
