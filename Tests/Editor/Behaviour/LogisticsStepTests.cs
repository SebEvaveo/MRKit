using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public class LogisticsStepTests
    {
        static readonly Target Zone = new() { Kind = TargetKind.AssignedZone };

        [TearDown]
        public void TearDown() => FakeWorld.Cleanup();

        [Test]
        public void Work_WalksThenWorksThenDone()
        {
            var world = new FakeWorld { WorkSeconds = 2f };
            world.Points["champ"] = new Vector3(0, 0, 2);
            var profile = FakeWorld.Profile(new WorkStep(), new StopStep());
            var unit = world.Unit();
            unit.AssignedZone = "champ";

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(new Vector3(0, 0, 2), unit.Destination);
            Assert.IsEmpty(world.Calls);   // Still walking.

            unit.Position = new Vector3(0, 0, 2);
            BehaviourRunner.Tick(profile, unit, 0.1f);
            CollectionAssert.AreEqual(new[] { "start" }, world.Calls);
            Assert.IsFalse(unit.HasDestination);

            BehaviourRunner.Tick(profile, unit, 1f);
            Assert.AreEqual(0, unit.StepIndex);   // 1.1 s of 2 s.
            BehaviourRunner.Tick(profile, unit, 1f);
            CollectionAssert.AreEqual(new[] { "start", "finish" }, world.Calls);
            Assert.IsTrue(unit.Stopped);
        }

        [Test]
        public void Work_NoAssignedZone_Fails()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new WorkStep { OnFail = 1 }, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);
        }

        [Test]
        public void Work_NothingToDo_Fails()
        {
            var world = new FakeWorld { CanStartWork = false };
            world.Points["champ"] = Vector3.zero;
            var profile = FakeWorld.Profile(new WorkStep { OnFail = 1 }, new WaitStep(9f, 9f));
            var unit = world.Unit();
            unit.AssignedZone = "champ";

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);
            CollectionAssert.AreEqual(new[] { "start" }, world.Calls);
        }

        [Test]
        public void Work_Restarted_MidWork_AbortsIt()
        {
            var world = new FakeWorld { WorkSeconds = 5f };
            world.Points["champ"] = Vector3.zero;
            var profile = FakeWorld.Profile(new WorkStep());
            var unit = world.Unit();
            unit.AssignedZone = "champ";

            BehaviourRunner.Tick(profile, unit, 0.1f);   // Already there: work starts.
            BehaviourRunner.Tick(profile, unit, 0.1f);
            BehaviourRunner.Restart(profile, unit);
            CollectionAssert.AreEqual(new[] { "start", "abort" }, world.Calls);
        }

        [Test]
        public void Transport_PicksUpThenDropsOff()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new TransportStep(), new StopStep());
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(world.HaulPickup, unit.Destination);

            unit.Position = world.HaulPickup;
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(world.HaulDestination, unit.Destination);
            CollectionAssert.AreEqual(new[] { "plan", "pickup" }, world.Calls);

            unit.Position = world.HaulDestination;
            BehaviourRunner.Tick(profile, unit, 0.1f);
            CollectionAssert.AreEqual(new[] { "plan", "pickup", "dropoff" }, world.Calls);
            Assert.IsTrue(unit.Stopped);
        }

        [Test]
        public void Transport_NothingToCarry_Fails()
        {
            var world = new FakeWorld { CanPlanHaul = false };
            var profile = FakeWorld.Profile(new TransportStep { OnFail = 1 }, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);
        }

        [Test]
        public void Transport_ItemTakenOnTheWay_FailsAndCancels()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new TransportStep { OnFail = 1 }, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            world.PickupExists = false;
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);
            CollectionAssert.Contains(world.Calls, "cancel");
        }

        [Test]
        public void Transport_TakenOutOfHands_FailsAtDropOff()
        {
            var world = new FakeWorld { StillCarried = false };
            var profile = FakeWorld.Profile(new TransportStep { OnFail = 1 }, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            unit.Position = world.HaulPickup;
            BehaviourRunner.Tick(profile, unit, 0.1f);
            unit.Position = world.HaulDestination;
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);
        }
    }
}
