using NUnit.Framework;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public class BehaviourRunnerTests
    {
        [TearDown]
        public void TearDown() => FakeWorld.Cleanup();

        [Test]
        public void Wait_Done_AdvancesToNextStep()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new WaitStep(1f, 1f), new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.5f);
            Assert.AreEqual(0, unit.StepIndex);
            BehaviourRunner.Tick(profile, unit, 0.6f);
            Assert.AreEqual(1, unit.StepIndex);
        }

        [Test]
        public void Stop_StopsTheUnit()
        {
            var world = new FakeWorld();
            var unit = world.Unit();

            BehaviourRunner.Tick(FakeWorld.Profile(new StopStep()), unit, 0.1f);
            Assert.IsTrue(unit.Stopped);
        }

        [Test]
        public void EndOfList_Stops()
        {
            var world = new FakeWorld();
            var unit = world.Unit();

            BehaviourRunner.Tick(FakeWorld.Profile(new WaitStep(0.1f, 0.1f)), unit, 0.2f);
            Assert.IsTrue(unit.Stopped);
        }

        [Test]
        public void Loop_JumpsBack()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new WaitStep(1f, 1f), new LoopStep(0));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 1.1f);   // Wait done -> Loop -> back to 0, same tick.
            Assert.AreEqual(0, unit.StepIndex);
            Assert.IsFalse(unit.Stopped);
            Assert.AreEqual(3, unit.EntryCount);
        }

        [Test]
        public void Timeout_GoesToFailStep()
        {
            var world = new FakeWorld();
            var wait = new WaitStep(10f, 10f) { Timeout = 1f, OnFail = 2 };
            var profile = FakeWorld.Profile(wait, new StopStep(), new WaitStep(5f, 5f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 1.5f);
            Assert.AreEqual(2, unit.StepIndex);
        }

        [Test]
        public void Failure_WithoutFailStep_Stops()
        {
            var world = new FakeWorld();
            var wait = new WaitStep(10f, 10f) { Timeout = 1f };   // OnFail = -1 by default.
            var unit = world.Unit();

            BehaviourRunner.Tick(FakeWorld.Profile(wait), unit, 1.5f);
            Assert.IsTrue(unit.Stopped);
        }

        [Test, Timeout(2000)]
        public void InstantLoop_DoesNotHang()
        {
            var world = new FakeWorld();
            var unit = world.Unit();

            Assert.DoesNotThrow(() => BehaviourRunner.Tick(FakeWorld.Profile(new LoopStep(0)), unit, 0.1f));
            Assert.IsFalse(unit.Stopped);   // Capped for this tick, still alive.
            Assert.AreEqual(16, unit.EntryCount);
        }

        [Test]
        public void SameSeed_SameTimeline()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new WaitStep(1f, 5f), new LoopStep(0));
            var a = world.Unit(42);
            var b = world.Unit(42);

            for (var i = 0; i < 50; i++)
            {
                BehaviourRunner.Tick(profile, a, 0.37f);
                BehaviourRunner.Tick(profile, b, 0.37f);
                Assert.AreEqual(a.EntryCount, b.EntryCount);
                Assert.AreEqual(a.StepDuration, b.StepDuration, 1e-6f);
            }
        }

        [Test]
        public void DifferentSeed_DifferentDurations()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new WaitStep(1f, 5f));
            var a = world.Unit(1);
            var b = world.Unit(2);

            BehaviourRunner.Tick(profile, a, 0f);
            BehaviourRunner.Tick(profile, b, 0f);
            Assert.AreNotEqual(a.StepDuration, b.StepDuration);
        }

        [Test]
        public void Restart_ReentersStep()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new StopStep(), new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            BehaviourRunner.Restart(profile, unit, 1);
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsFalse(unit.Stopped);
            Assert.AreEqual(1, unit.StepIndex);
        }

        [Test]
        public void Timing_IsFrameRateIndependent()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new WaitStep(1f, 5f), new LoopStep(0));
            var coarse = world.Unit(7);
            var fine = world.Unit(7);

            for (var i = 0; i < 100; i++)
                BehaviourRunner.Tick(profile, coarse, 0.37f);
            for (var i = 0; i < 740; i++)
                BehaviourRunner.Tick(profile, fine, 0.05f);

            Assert.AreEqual(coarse.EntryCount, fine.EntryCount);
        }

        [Test]
        public void Restart_ExitsEnteredStep_AndResetsState()
        {
            var world = new FakeWorld();
            var probe = new ExitProbeStep();
            var profile = FakeWorld.Profile(probe, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            unit.SpeedFactor = 3f;
            unit.Carry = 2f;
            BehaviourRunner.Restart(profile, unit, 1);

            Assert.AreEqual(1, probe.Exits);
            Assert.AreEqual(1f, unit.SpeedFactor);
            Assert.AreEqual(0f, unit.Carry);
        }

        [Test]
        public void StepLink_Defaults()
        {
            Assert.AreEqual(-1, new WaitStep().OnFail.Index);
            Assert.AreEqual(0, new LoopStep().To.Index);
            Assert.AreEqual(-1, StepLink.None.Index);
        }

        [Test]
        public void Loop_WithInvalidTarget_Fails()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new LoopStep(-1));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsTrue(unit.Stopped);   // Failed, OnFail = None -> stop.
        }

        [Test]
        public void MaxSeed_DoesNotThrow()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new WaitStep(1f, 5f), new LoopStep(0));
            var unit = world.Unit(uint.MaxValue);

            Assert.DoesNotThrow(() => BehaviourRunner.Tick(profile, unit, 6f));
        }

        sealed class ExitProbeStep : BehaviourStep
        {
            public int Exits;
            public override StepStatus Tick(UnitContext unit, float deltaTime) => StepStatus.Running;
            public override void Exit(UnitContext unit) => Exits++;
        }
    }
}
