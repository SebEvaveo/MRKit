using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Net.Tests
{
    public class NetModuleInstallTests
    {
        GameObject m_Root;

        [SetUp]
        public void SetUp() => m_Root = new GameObject("NetModuleInstallTests");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(m_Root);

        MRContext Context()
        {
            var ctx = new MRContext();
            ctx.Register(new MRHost { Root = m_Root, Text = key => key });
            return ctx;
        }

        [Test]
        public void Install_RegistersSessionAndRoleStep()
        {
            var ctx = Context();
            var steps = new List<IStartupStep>();
            new NetModule("Test").Install(ctx, steps);

            Assert.AreEqual(1, steps.Count);
            Assert.IsInstanceOf<RoleStep>(steps[0]);
            Assert.IsTrue(ctx.TryGet<ISession>(out _));
            Assert.IsTrue(ctx.TryGet<IRoleChoice>(out _));
            Assert.AreEqual(1, m_Root.GetComponents<NetSessionRunner>().Length);
        }

        [Test]
        public void Install_Replayed_DoesNotDuplicateRunner()
        {
            new NetModule("Test").Install(Context(), new List<IStartupStep>());
            new NetModule("Test").Install(Context(), new List<IStartupStep>());
            Assert.AreEqual(1, m_Root.GetComponents<NetSessionRunner>().Length);
        }
    }
}
