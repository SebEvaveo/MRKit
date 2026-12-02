using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.UI.Tests
{
    public class XrUiSetupTests
    {
        GameObject m_Go;

        [TearDown]
        public void TearDown()
        {
            if (m_Go != null)
                Object.DestroyImmediate(m_Go);
        }

        [Test]
        public void HeadReady_FalseWithoutCamera()
        {
            Assert.IsFalse(XrUiSetup.HeadReady(null, 0f));
        }

        [Test]
        public void HeadReady_TrueOnceTheHeadMoved()
        {
            m_Go = new GameObject("head", typeof(Camera));
            m_Go.transform.position = new Vector3(0f, 1.6f, 0f);
            Assert.IsTrue(XrUiSetup.HeadReady(m_Go.GetComponent<Camera>(), float.MaxValue));
        }

        [Test]
        public void HeadReady_IdentityPoseWaitsForTheGrace()
        {
            m_Go = new GameObject("head", typeof(Camera));
            Assert.IsFalse(XrUiSetup.HeadReady(m_Go.GetComponent<Camera>(), float.MaxValue));
            Assert.IsTrue(XrUiSetup.HeadReady(m_Go.GetComponent<Camera>(), float.MinValue));
        }

        [Test]
        public void SpawnPanel_NullPrefabReturnsNull()
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            Assert.IsNull(XrUiSetup.SpawnPanel(null, "p", 1f));
        }
    }
}
