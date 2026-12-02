using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.UI.Tests
{
    /// <summary>
    /// MRPanelColliders outside Play (2026-11-25) : XRI fills <c>XRGrabInteractable.colliders</c> only in its runtime
    /// Awake, so the handle went unresolved in the Editor and stayed where the prefab left it (the Egypte card's handle
    /// sat 3,4 units under its bar). The handle must be found from the hierarchy as well.
    /// </summary>
    public class MRPanelCollidersTests
    {
        GameObject m_Root;

        [TearDown]
        public void TearDown()
        {
            if (m_Root != null)
                Object.DestroyImmediate(m_Root);
        }

        (MRPanelColliders panel, BoxCollider body, BoxCollider handle) Build(bool withKeyCollider)
        {
            m_Root = new GameObject("Panel", typeof(Rigidbody), typeof(XRGrabInteractable));
            var handle = new GameObject("Handle", typeof(BoxCollider)).GetComponent<BoxCollider>();
            handle.transform.SetParent(m_Root.transform, false);
            if (withKeyCollider)
            {
                // A 3D key under the grabbable: never the handle.
                var key = new GameObject("Key", typeof(MRKey), typeof(BoxCollider));
                key.transform.SetParent(m_Root.transform, false);
                key.transform.SetAsFirstSibling();
            }
            var document = new GameObject("Document", typeof(BoxCollider), typeof(UIDocument));
            document.transform.SetParent(m_Root.transform, false);
            var panel = document.AddComponent<MRPanelColliders>();
            return (panel, document.GetComponent<BoxCollider>(), handle);
        }

        [Test]
        public void OutsidePlay_BodyIsTheDocumentsCollider()
        {
            var (panel, body, _) = Build(false);
            panel.FitColliders();
            Assert.AreSame(body, panel.Body);
        }

        [Test]
        public void OutsidePlay_HandleIsFoundWithoutXriColliderList()
        {
            var (panel, _, handle) = Build(false);
            panel.FitColliders();
            Assert.AreSame(handle, panel.Handle);
        }

        [Test]
        public void OutsidePlay_HandleIsNeverAKeyNorTheBody()
        {
            var (panel, body, handle) = Build(true);
            panel.FitColliders();
            Assert.AreSame(handle, panel.Handle);
            Assert.AreNotSame(body, panel.Handle);
        }

        [Test]
        public void OutsidePlay_NoLayoutWritesNothing()
        {
            var (panel, body, handle) = Build(false);
            body.size = new Vector3(1f, 2f, 3f);
            handle.center = new Vector3(4f, 5f, 6f);
            panel.FitColliders();   // no panel / layout in a bare test object: colliders must stay as authored
            Assert.AreEqual(new Vector3(1f, 2f, 3f), body.size);
            Assert.AreEqual(new Vector3(4f, 5f, 6f), handle.center);
            Assert.IsTrue(body.enabled && handle.enabled);
        }
    }
}
