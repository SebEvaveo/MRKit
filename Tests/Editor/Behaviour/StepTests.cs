using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public class StepTests
    {
        static Target Point(string name) => new() { Kind = TargetKind.Point, Name = name };

        [TearDown]
        public void TearDown() => FakeWorld.Cleanup();

        [Test]
        public void GoTo_SetsDestination_DoneOnArrival()
        {
            var world = new FakeWorld();
            world.Points["puits"] = new Vector3(1, 0, 0);
            var profile = FakeWorld.Profile(new GoToStep { Target = Point("puits"), Tolerance = 0.05f }, new StopStep());
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsTrue(unit.HasDestination);
            Assert.AreEqual(new Vector3(1, 0, 0), unit.Destination);
            Assert.AreEqual(0, unit.StepIndex);

            unit.Position = new Vector3(0.98f, 0, 0);   // The mover got there.
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsTrue(unit.Stopped);
            Assert.IsFalse(unit.HasDestination);
        }

        [Test]
        public void GoTo_AssignedZone_UsesUnitZone()
        {
            var world = new FakeWorld();
            world.Points["champ"] = new Vector3(0, 0, 2);
            var profile = FakeWorld.Profile(new GoToStep { Target = new Target { Kind = TargetKind.AssignedZone } });
            var unit = world.Unit();
            unit.AssignedZone = "champ";

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(new Vector3(0, 0, 2), unit.Destination);
        }

        [Test]
        public void GoTo_UnknownTarget_Fails()
        {
            var world = new FakeWorld();
            var goTo = new GoToStep { Target = Point("nulle-part"), OnFail = 1 };
            var profile = FakeWorld.Profile(goTo, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);
        }

        [Test]
        public void IfHas_True_Continues_False_Jumps()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new IfHasStep { Item = "houe", Else = 2 }, new WaitStep(9f, 9f), new WaitStep(9f, 9f));

            var without = world.Unit();
            BehaviourRunner.Tick(profile, without, 0.1f);
            Assert.AreEqual(2, without.StepIndex);

            world.Items.Add("houe");
            var with = world.Unit();
            BehaviourRunner.Tick(profile, with, 0.1f);
            Assert.AreEqual(1, with.StepIndex);
        }

        [Test]
        public void RandomBranch_FollowsWeights()
        {
            var branch = new RandomBranchStep();
            branch.Branches.Add(new RandomBranchStep.Branch { Step = 1, Weight = 70 });
            branch.Branches.Add(new RandomBranchStep.Branch { Step = 2, Weight = 30 });

            int first = 0, second = 0;
            var rng = new System.Random(123);
            for (var i = 0; i < 1000; i++)
            {
                var pick = branch.Pick(rng);
                if (pick == 1) first++;
                else if (pick == 2) second++;
            }
            Assert.AreEqual(1000, first + second);
            Assert.That(first, Is.InRange(640, 760));
        }

        [Test]
        public void RandomBranch_JumpsToPick()
        {
            var world = new FakeWorld();
            var branch = new RandomBranchStep();
            branch.Branches.Add(new RandomBranchStep.Branch { Step = 2, Weight = 1 });
            var profile = FakeWorld.Profile(branch, new WaitStep(9f, 9f), new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(2, unit.StepIndex);
        }

        [Test]
        public void RandomBranch_Empty_Fails()
        {
            var world = new FakeWorld();
            var unit = world.Unit();

            BehaviourRunner.Tick(FakeWorld.Profile(new RandomBranchStep()), unit, 0.1f);
            Assert.IsTrue(unit.Stopped);   // Failed, OnFail = -1.
        }

        [Test]
        public void GoTo_ArrivalIgnoresHeight()
        {
            var world = new FakeWorld();
            world.Points["puits"] = new Vector3(1, 0.2f, 0);
            var profile = FakeWorld.Profile(new GoToStep { Target = Point("puits"), Tolerance = 0.05f }, new StopStep());
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            unit.Position = new Vector3(1, 0, 0);   // NavMesh Y differs from the marker Y.
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsTrue(unit.Stopped);
        }

        [Test]
        public void GoTo_Exit_ResetsSpeedFactor()
        {
            var world = new FakeWorld();
            world.Points["puits"] = new Vector3(1, 0, 0);
            var profile = FakeWorld.Profile(new GoToStep { Target = Point("puits"), SpeedFactor = 2f, Tolerance = 0.05f }, new StopStep());
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(2f, unit.SpeedFactor);
            unit.Position = new Vector3(1, 0, 0);
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1f, unit.SpeedFactor);
        }

        [Test]
        public void RandomBranch_NoneBranch_ContinuesToNextStep()
        {
            var world = new FakeWorld();
            var branch = new RandomBranchStep();
            branch.Branches.Add(new RandomBranchStep.Branch { Step = StepLink.None, Weight = 1 });
            var profile = FakeWorld.Profile(branch, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsFalse(unit.Stopped);
            Assert.AreEqual(1, unit.StepIndex);
        }

        [Test]
        public void RandomBranch_ZeroWeightOnly_Fails()
        {
            var world = new FakeWorld();
            var branch = new RandomBranchStep();
            branch.Branches.Add(new RandomBranchStep.Branch { Step = 1, Weight = 0 });
            var unit = world.Unit();

            BehaviourRunner.Tick(FakeWorld.Profile(branch, new WaitStep(9f, 9f)), unit, 0.1f);
            Assert.IsTrue(unit.Stopped);
        }

        [Test]
        public void IfHas_ElseNone_Missing_ContinuesToNextStep()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new IfHasStep { Item = "houe", Else = StepLink.None }, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);
        }
    }
}
