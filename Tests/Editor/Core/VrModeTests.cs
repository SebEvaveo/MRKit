using Evaveo.MRKit.VR;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Core.Tests
{
    public class VrModeTests
    {
        [Test]
        public void ResolveRoom_PrefersDefinitionRoom()
        {
            var xp = new GameObject("XpRoom");
            var kit = new GameObject("KitRoom");
            try
            {
                Assert.AreSame(xp, VrMode.ResolveRoom(xp, kit));
                Assert.AreSame(kit, VrMode.ResolveRoom(null, kit));
            }
            finally
            {
                Object.DestroyImmediate(xp);
                Object.DestroyImmediate(kit);
            }
        }

        /// <summary>Plus de pièce dans le Kit (plan 5 tâche 12) : sans pièce sur la fiche ni dans VRShell, rien, sans lever.</summary>
        [Test]
        public void ResolveRoom_ReturnsNull_WhenNoRoomAnywhere()
        {
            Assert.IsNull(VrMode.ResolveRoom(null, null));
            var destroyed = new GameObject("Destroyed");
            Object.DestroyImmediate(destroyed);
            Assert.IsNull(VrMode.ResolveRoom(destroyed, null), "une pièce détruite compte comme absente");
        }

        /// <summary>Le Kit ne livre plus de pièce VR : VRShell n'en désigne aucune par défaut.</summary>
        [Test]
        public void VrShell_HasNoDefaultRoom()
        {
            Assert.IsFalse(System.IO.File.Exists("Packages/com.evaveo.mrkit/Runtime/Modules/VR/PF_VR_Room.prefab"), "PF_VR_Room doit vivre dans Assets/_Art/VR");
            var yaml = System.IO.File.ReadAllText("Packages/com.evaveo.mrkit/Runtime/Modules/VR/VRShell.unity");
            StringAssert.Contains("m_DefaultRoom: {fileID: 0}", yaml);
        }

        [Test]
        public void TopPose_KeepsYawOnly_AndLifts()
        {
            var tilted = Quaternion.Euler(20f, 90f, 10f);
            var pose = VrTable.TopPoseOf(new Vector3(1f, 0.75f, 2f), tilted, 0.02f);
            Assert.AreEqual(0.77f, pose.position.y, 1e-5f);
            var euler = pose.rotation.eulerAngles;
            Assert.AreEqual(0f, Mathf.DeltaAngle(euler.x, 0f), 1e-3f);
            Assert.AreEqual(0f, Mathf.DeltaAngle(euler.z, 0f), 1e-3f);
            Assert.AreEqual(90f, euler.y, 2f);
        }

        [Test]
        public void TopPose_StraightUpTable_FallsBackToWorldForward()
        {
            var pose = VrTable.TopPoseOf(Vector3.zero, Quaternion.Euler(-90f, 0f, 0f), 0f);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, pose.rotation), 1e-3f);
        }
    }
}
