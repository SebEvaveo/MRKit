using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Lighting.Tests
{
    public sealed class BoardFingerprintTests
    {
        static readonly Matrix4x4 A = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one);
        static readonly Matrix4x4 B = Matrix4x4.TRS(new Vector3(0.01f, 0, 0), Quaternion.identity, Vector3.one);

        [Test]
        public void FingerprintIgnoresOrder()
        {
            var one = BoardFingerprint.Compute(new[] { ("0", "m1", "a", A, true), ("1", "m2", "b", B, true) });
            var two = BoardFingerprint.Compute(new[] { ("1", "m2", "b", B, true), ("0", "m1", "a", A, true) });
            Assert.AreEqual(one, two);
        }

        [Test]
        public void FingerprintChangesWhenRendererMovesOrDisabled()
        {
            var baseline = BoardFingerprint.Compute(new[] { ("0", "m1", "a", A, true) });
            Assert.AreNotEqual(baseline, BoardFingerprint.Compute(new[] { ("0", "m1", "a", B, true) }), "moved");
            Assert.AreNotEqual(baseline, BoardFingerprint.Compute(new[] { ("0", "m1", "a", A, false) }), "switched off");
            Assert.AreNotEqual(baseline, BoardFingerprint.Compute(new[] { ("0", "m1", "c", A, true) }), "material changed");
        }
    }
}
