using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public class MoveStepTests
    {
        [TearDown] public void TearDown() => FakeWorld.Cleanup();

        static void Arrive(UnitContext unit) => unit.Position = unit.Destination;

        [Test]
        public void Patrol_Order_VisitsPointsThenDoneAfterLaps()
        {
            var world = new FakeWorld();
            world.Routes["ronde"] = new List<Vector3> { new(1, 0, 0), new(2, 0, 0) };
            var patrol = new PatrolStep { Route = "ronde", Mode = PatrolMode.Order, Laps = 1 };
            var profile = FakeWorld.Profile(patrol, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(new Vector3(1, 0, 0), unit.Destination);
            Arrive(unit);
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(new Vector3(2, 0, 0), unit.Destination);
            Arrive(unit);
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);   // One lap done.
        }

        [Test]
        public void Patrol_Infinite_Wraps()
        {
            var world = new FakeWorld();
            world.Routes["ronde"] = new List<Vector3> { new(1, 0, 0), new(2, 0, 0) };
            var profile = FakeWorld.Profile(new PatrolStep { Route = "ronde", Laps = 0 });
            var unit = world.Unit();
            var visited = new List<float>();

            for (var i = 0; i < 5; i++) { BehaviourRunner.Tick(profile, unit, 0.1f); visited.Add(unit.Destination.x); Arrive(unit); }
            Assert.AreEqual(0, unit.StepIndex);
            CollectionAssert.AreEqual(new[] { 1f, 2f, 1f, 2f, 1f }, visited);
        }

        [Test]
        public void Patrol_PingPong_Reverses()
        {
            var world = new FakeWorld();
            world.Routes["r"] = new List<Vector3> { new(1, 0, 0), new(2, 0, 0), new(3, 0, 0) };
            var profile = FakeWorld.Profile(new PatrolStep { Route = "r", Mode = PatrolMode.PingPong });
            var unit = world.Unit();
            var visited = new List<float>();

            for (var i = 0; i < 5; i++) { BehaviourRunner.Tick(profile, unit, 0.1f); visited.Add(unit.Destination.x); Arrive(unit); }
            CollectionAssert.AreEqual(new[] { 1f, 2f, 3f, 2f, 1f }, visited);
        }

        [Test]
        public void Patrol_UnknownRoute_Fails()
        {
            var world = new FakeWorld();
            var unit = world.Unit();

            BehaviourRunner.Tick(FakeWorld.Profile(new PatrolStep { Route = "?" }), unit, 0.1f);
            Assert.IsTrue(unit.Stopped);
        }

        [Test]
        public void Wander_HopsWithinRadius_UntilDuration()
        {
            var world = new FakeWorld();
            var wander = new WanderStep { Radius = 0.5f, MinSeconds = 3f, MaxSeconds = 3f, MinPause = 0f, MaxPause = 0f };
            var profile = FakeWorld.Profile(wander, new WaitStep(9f, 9f));
            var unit = world.Unit(3);

            for (var i = 0; i < 20 && unit.StepIndex == 0; i++)
            {
                BehaviourRunner.Tick(profile, unit, 0.2f);
                if (unit.StepIndex == 0)
                    Assert.LessOrEqual(new Vector2(unit.Destination.x, unit.Destination.z).magnitude, 0.5f + 1e-4f);
                Arrive(unit);
            }
            Assert.AreEqual(1, unit.StepIndex);
        }

        [Test]
        public void Wander_Zone_UsesResolvedPoint()
        {
            var world = new FakeWorld();
            world.Points["ferme"] = new Vector3(4, 0, 4);
            var wander = new WanderStep { Area = new Target { Kind = TargetKind.Zone, Name = "ferme" }, MinSeconds = 9f, MaxSeconds = 9f };
            var unit = world.Unit();

            BehaviourRunner.Tick(FakeWorld.Profile(wander), unit, 0.1f);
            Assert.AreEqual(new Vector3(4, 0, 4), unit.Destination);
        }

        [Test]
        public void Wander_SameSeed_SameHops()
        {
            var world = new FakeWorld();
            var wander = new WanderStep { Radius = 1f, MinSeconds = 99f, MaxSeconds = 99f, MinPause = 0f, MaxPause = 0f };
            var profile = FakeWorld.Profile(wander);
            var a = world.Unit(9);
            var b = world.Unit(9);

            for (var i = 0; i < 10; i++)
            {
                BehaviourRunner.Tick(profile, a, 0.1f); Arrive(a);
                BehaviourRunner.Tick(profile, b, 0.1f); Arrive(b);
                Assert.AreEqual(a.Destination, b.Destination);
            }
        }

        [Test]
        public void Follow_KeepsDistance_AndTracksTarget()
        {
            var world = new FakeWorld();
            world.Units["mere"] = new Vector3(5, 0, 0);
            var follow = new FollowStep { Target = new Target { Kind = TargetKind.Unit, Name = "mere" }, Distance = 1f, MinSeconds = 99f, MaxSeconds = 99f };
            var unit = world.Unit();
            var profile = FakeWorld.Profile(follow);

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(4f, unit.Destination.x, 1e-4f);   // 1 m short of the target, on the line.

            world.Units["mere"] = new Vector3(0, 0, 8);
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(7f, unit.Destination.z, 1e-4f);   // Unit still at origin (no mover).
        }

        [Test]
        public void Follow_TargetGone_Fails()
        {
            var world = new FakeWorld();
            var unit = world.Unit();
            var follow = new FollowStep { Target = new Target { Kind = TargetKind.Unit, Name = "?" } };

            BehaviourRunner.Tick(FakeWorld.Profile(follow), unit, 0.1f);
            Assert.IsTrue(unit.Stopped);
        }

        [Test]
        public void Flee_NoThreat_Done_Immediately()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new FleeStep { Radius = 1f }, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual(1, unit.StepIndex);
        }

        [Test]
        public void Flee_Threat_RunsAway()
        {
            var world = new FakeWorld { Threat = new Vector3(0.2f, 0, 0) };
            var profile = FakeWorld.Profile(new FleeStep { Radius = 1f, FleeDistance = 2f });
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.Less(unit.Destination.x, -1f);   // Away from the hand.
        }

        [Test]
        public void Flee_SameThreat_DoesNotRepathEveryTick()
        {
            var world = new FakeWorld { Threat = new Vector3(0.2f, 0, 0) };
            var profile = FakeWorld.Profile(new FleeStep { Radius = 1f, FleeDistance = 2f });
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            unit.PathPending = false;
            unit.Position += new Vector3(-0.05f, 0, 0);   // Moved a bit: the raw goal shifts slightly.
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsFalse(unit.PathPending);
        }

        [Test]
        public void Flee_DashFinished_ThreatStillThere_Reaims()
        {
            var world = new FakeWorld { Threat = new Vector3(0.2f, 0, 0) };
            var profile = FakeWorld.Profile(new FleeStep { Radius = 5f, FleeDistance = 2f });
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Arrive(unit);
            unit.PathPending = false;
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsTrue(unit.PathPending);
        }

        [Test]
        public void Follow_DestinationYRewritten_DoesNotRepath()
        {
            var world = new FakeWorld();
            world.Units["mere"] = new Vector3(5, 0, 0);
            var follow = new FollowStep { Target = new Target { Kind = TargetKind.Unit, Name = "mere" }, Distance = 1f, MinSeconds = 99f, MaxSeconds = 99f };
            var unit = world.Unit();
            var profile = FakeWorld.Profile(follow);

            BehaviourRunner.Tick(profile, unit, 0.1f);
            unit.Destination += new Vector3(0, 0.7f, 0);   // The mover snaps Destination to the navmesh height.
            unit.PathPending = false;
            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.IsFalse(unit.PathPending);
        }

        [Test]
        public void PlayAnim_SetsTrigger_WaitsDuration()
        {
            var world = new FakeWorld();
            var profile = FakeWorld.Profile(new PlayAnimStep { Trigger = "Peck", Seconds = 1f }, new WaitStep(9f, 9f));
            var unit = world.Unit();

            BehaviourRunner.Tick(profile, unit, 0.1f);
            Assert.AreEqual("Peck", unit.AnimTrigger);
            BehaviourRunner.Tick(profile, unit, 1f);
            Assert.AreEqual(1, unit.StepIndex);
        }
    }
}
