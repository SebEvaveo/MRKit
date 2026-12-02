using System;
using NUnit.Framework;

namespace Evaveo.MRKit.Net.Tests
{
    public class SharedStateProtocolTests
    {
        [Test]
        public void ValueWithPipeAndNewlineRoundTrips()
        {
            const string value = "a|b\nc\\d\re";
            var line = SharedStateProtocol.EncodeSet(7, "exp.pole", value);
            Assert.IsFalse(line.Contains("\n") || line.Contains("\r"));
            Assert.IsTrue(SharedStateProtocol.TryDecodeSet(line, out var seq, out var key, out var back));
            Assert.AreEqual(7, seq);
            Assert.AreEqual("exp.pole", key);
            Assert.AreEqual(value, back);

            Assert.IsTrue(SharedStateProtocol.TryDecodeRequest(SharedStateProtocol.EncodeRequest("k", value), out key, out back));
            Assert.AreEqual("k", key);
            Assert.AreEqual(value, back);
        }

        [Test]
        public void RejectsBadKey()
        {
            Assert.Throws<ArgumentException>(() => SharedStateProtocol.EncodeSet(1, "A B", "x"));
            Assert.Throws<ArgumentException>(() => SharedStateProtocol.EncodeRequest("A B", "x"));
        }
    }
}
