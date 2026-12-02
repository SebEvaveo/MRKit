using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Behaviour.Tests
{
    public class UnitMoverTests
    {
        static UnitContext Unit(Vector3 destination)
        {
            var unit = new UnitContext();
            unit.MoveTo(destination);
            return unit;
        }

        [Test]
        public void Moves_TowardDestination_AtSpeed()
        {
            var unit = Unit(new Vector3(10, 0, 0));
            var budget = 1;

            UnitMover.Advance(unit, new FakePaths(), 2f, 1f, ref budget);
            Assert.AreEqual(2f, unit.Position.x, 1e-4f);
            Assert.AreEqual(0, budget);
        }

        [Test]
        public void PutDownOffTheMesh_WalksToItInsteadOfJumping()
        {
            var unit = Unit(new Vector3(10, 0, 0));
            unit.Position = new Vector3(0, 0, 1);   // Landed 1 m beside the mesh.
            var budget = 1;

            UnitMover.Advance(unit, new FakePaths { StartOnMesh = Vector3.zero }, 0.25f, 1f, ref budget);
            Assert.AreEqual(0.75f, unit.Position.z, 1e-4f);   // Moved toward the mesh start, no jump onto it.
            Assert.AreEqual(0f, unit.Position.x, 1e-4f);
        }

        [Test]
        public void StopsExactlyAtEnd_NoOvershoot()
        {
            var unit = Unit(new Vector3(1, 0, 0));
            var budget = 1;

            UnitMover.Advance(unit, new FakePaths(), 5f, 1f, ref budget);
            Assert.AreEqual(new Vector3(1, 0, 0), unit.Position);
        }

        [Test]
        public void Destination_IsRewrittenToProjectedEnd()
        {
            var unit = Unit(new Vector3(1, 2, 0));
            var budget = 1;

            UnitMover.Advance(unit, new FakePaths { ProjectY = 0.3f }, 1f, 0.01f, ref budget);
            Assert.AreEqual(0.3f, unit.Destination.y, 1e-5f);
        }

        [Test]
        public void NoBudget_WaitsWithoutMoving()
        {
            var unit = Unit(new Vector3(10, 0, 0));
            var budget = 0;

            UnitMover.Advance(unit, new FakePaths(), 2f, 1f, ref budget);
            Assert.AreEqual(Vector3.zero, unit.Position);
            Assert.IsTrue(unit.PathPending);
        }

        [Test]
        public void Unreachable_ClearsDestination()
        {
            var unit = Unit(new Vector3(5, 0, 0));
            var budget = 1;

            UnitMover.Advance(unit, new FakePaths { Unreachable = new Vector3(5, 0, 0) }, 2f, 1f, ref budget);
            Assert.IsFalse(unit.HasDestination);   // GoTo sees this and fails -> OnFail.
        }

        [Test]
        public void PathComputedOnce_PerDestination()
        {
            var paths = new FakePaths();
            var unit = Unit(new Vector3(10, 0, 0));
            for (var i = 0; i < 5; i++)
            {
                var budget = 1;
                UnitMover.Advance(unit, paths, 1f, 0.1f, ref budget);
            }
            Assert.AreEqual(1, paths.Calls);
        }

        [Test]
        public void Facing_FollowsMovement_Horizontal()
        {
            var unit = Unit(new Vector3(0, 1, 5));
            var budget = 1;

            UnitMover.Advance(unit, new FakePaths(), 1f, 0.5f, ref budget);
            Assert.AreEqual(0f, unit.Facing.y, 1e-5f);
            Assert.AreEqual(1f, unit.Facing.z, 1e-4f);
        }

        [Test]
        public void SpeedFactor_Applies()
        {
            var unit = Unit(new Vector3(10, 0, 0));
            unit.SpeedFactor = 0.5f;
            var budget = 1;

            UnitMover.Advance(unit, new FakePaths(), 2f, 1f, ref budget);
            Assert.AreEqual(1f, unit.Position.x, 1e-4f);
        }
    }
}
