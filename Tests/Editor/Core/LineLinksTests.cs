using System;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Core.Tests
{
    public class LineLinksTests
    {
        Func<string, int, int, Action<string>, ILineLink> m_Saved;

        [SetUp]
        public void SetUp() => m_Saved = LineLinks.Factory;

        [TearDown]
        public void TearDown() => LineLinks.Factory = m_Saved;

        sealed class FakeLink : ILineLink
        {
            public bool Connected => false;
            public string HostAddress => "";
            public void StartHost() { }
            public void StartClient() { }
            public void Stop() { }
            public void Send(string line) { }
            public void Pump() { }
            public bool TryReceive(out int peer, out string line) { peer = 0; line = null; return false; }
        }

        [Test]
        public void Create_WithoutFactory_Throws_WithMessage()
        {
            LineLinks.Factory = null;
            var e = Assert.Throws<InvalidOperationException>(() => LineLinks.Create("svc", 1, 2, null));
            StringAssert.Contains("aucun module réseau n'a fourni de lien", e.Message);
        }

        [Test]
        public void Create_UsesFactory_WithArguments()
        {
            string got = null;
            var link = new FakeLink();
            LineLinks.Factory = (s, b, t, log) => { got = $"{s}|{b}|{t}|{log != null}"; return link; };
            Assert.AreSame(link, LineLinks.Create("svc", 47811, 47812, _ => { }));
            Assert.AreEqual("svc|47811|47812|True", got);
        }
    }
}
