using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Tests
{
    public sealed class OptimisationLogTests
    {
        static OptimisationLog TwoOnSameTarget(out OptimisationEntry older, out OptimisationEntry newer)
        {
            var log = new OptimisationLog();
            older = log.Add("Experis", "CapTexture", "guid1:", "android.maxSize", "2048", "512");
            newer = log.Add("Experis", "CapTexture", "guid1:", "android.maxSize", "512", "256");
            return log;
        }

        [Test]
        public void RevertOkWhenValueUnchanged()
        {
            var log = new OptimisationLog();
            var e = log.Add("Experis", "Hide", "guid:path", "enabled", "1", "0");
            Assert.AreEqual(RevertCheck.Ok, log.CanRevert(e.Id, "0"));
        }

        [Test]
        public void RevertRefusedWhenValueChangedByHand()
        {
            var log = new OptimisationLog();
            var e = log.Add("Experis", "Hide", "guid:path", "enabled", "1", "0");
            Assert.AreEqual(RevertCheck.ChangedSince, log.CanRevert(e.Id, "1"));
        }

        [Test]
        public void RevertNeedsNewerEntryFirst()
        {
            var log = TwoOnSameTarget(out var older, out var newer);
            Assert.AreEqual(RevertCheck.NewerEntryFirst, log.CanRevert(older.Id, "256"));
            Assert.AreEqual(RevertCheck.Ok, log.CanRevert(newer.Id, "256"));
            log.MarkReverted(newer.Id);
            Assert.AreEqual(RevertCheck.Ok, log.CanRevert(older.Id, "512"), "once the newer one is undone");
        }

        [Test]
        public void RevertTwiceRefused()
        {
            var log = new OptimisationLog();
            var e = log.Add("Experis", "Hide", "guid:path", "enabled", "1", "0");
            log.MarkReverted(e.Id);
            Assert.AreEqual(RevertCheck.AlreadyReverted, log.CanRevert(e.Id, "1"));
            Assert.AreEqual(RevertCheck.Unknown, log.CanRevert("nope", "1"));
        }

        [Test]
        public void RoundTripJson()
        {
            var log = new OptimisationLog();
            var e = log.Add("Experis", "Merge", "guid:Interieur/Z1", "merged", "", "3");
            e.CreatedAssets = new[] { "Assets/A.asset", "Assets/B.asset" };
            var back = JsonUtility.FromJson<OptimisationLog>(JsonUtility.ToJson(log));
            Assert.AreEqual(1, back.Entries.Count);
            Assert.AreEqual(e.Id, back.Entries[0].Id);
            CollectionAssert.AreEqual(e.CreatedAssets, back.Entries[0].CreatedAssets);
        }
    }
}
