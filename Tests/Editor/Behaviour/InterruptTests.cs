using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public class InterruptTests
    {
        [TearDown] public void TearDown() => FakeWorld.Cleanup();

        static BehaviourProfile WanderWithFlee(FakeWorld world)
        {
            var profile = FakeWorld.Profile(new WanderStep { Radius = 1f, MinSeconds = 99f, MaxSeconds = 99f, MinPause = 0f, MaxPause = 0f });
            profile.Interrupts.Add(new FleeStep { Radius = 1f, FleeDistance = 2f });
            return profile;
        }

        [Test]
        public void Threat_InterruptsRunningStep()
        {
            var world = new FakeWorld();
            var profile = WanderWithFlee(world);
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(-1, unit.InterruptIndex);

            world.Threat = new Vector3(0.2f, 0, 0);
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(0, unit.InterruptIndex);
            Assert.Less(unit.Destination.x, -1f);   // Fleeing, not wandering.
        }

        [Test]
        public void AfterInterrupt_ResumesInterruptedStep()
        {
            var world = new FakeWorld { Threat = new Vector3(0.2f, 0, 0) };
            var profile = WanderWithFlee(world);
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            world.Threat = null;
            unit.Position = unit.Destination;         // Dash finished.
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(-1, unit.InterruptIndex);
            Assert.AreEqual(0, unit.StepIndex);
            Assert.IsTrue(unit.HasDestination);       // Wander re-entered, new hop.
        }

        [Test]
        public void StoppedUnit_IsNotInterrupted()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new StopStep());
            profile.Interrupts.Add(new FleeStep { Radius = 1f });
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);   // StopStep stops the unit.
            Assert.IsTrue(unit.Stopped);
            world.Threat = new Vector3(0.2f, 0, 0);      // A hand shows up afterwards.
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsTrue(unit.Stopped);
            Assert.AreEqual(-1, unit.InterruptIndex);
        }

        [Test]
        public void Restart_ClearsInterrupt()
        {
            var world = new FakeWorld { Threat = new Vector3(0.2f, 0, 0) };
            var profile = WanderWithFlee(world);
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            BehaviourRunner.Restart(profile, unit);
            Assert.AreEqual(-1, unit.InterruptIndex);
        }
    }
}
