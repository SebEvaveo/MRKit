#if UNITY_EDITOR
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Hands.Tests
{
    /// <summary>
    /// The physics hand bones must never hit the rig's own hand models: a solid collider on the visual hand would
    /// shove the bones (and the food) around. The rig may only carry triggers, or solids on layers that ignore Hands.
    /// </summary>
    public class RigCollidersTests
    {
        const string k_Rig = "Packages/com.evaveo.mrkit/Runtime/Core/Rig/MRInteractionSetup.prefab";

        [Test]
        public void Rig_HasNoSolidColliderTouchingTheHands()
        {
            var hands = LayerMask.NameToLayer("Hands");
            Assert.That(hands, Is.GreaterThanOrEqualTo(0), "layer Hands");
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(k_Rig);
            Assert.IsNotNull(rig, k_Rig);
            foreach (var c in rig.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger || Physics.GetIgnoreLayerCollision(hands, c.gameObject.layer))
                    continue;
                Assert.Fail($"solid collider on the rig hits the physics hands: {c.transform.parent?.name}/{c.name} ({c.GetType().Name})");
            }
        }
    }
}
#endif
