using NUnit.Framework;

namespace Evaveo.MRKit.Platform.Pico.Tests
{
    /// <summary>Pincement (distances mesurées sur PICO 4 Ultra : doigts collés ~3 cm, valeur du système bloquée vers 0,7).</summary>
    public class PinchLatchTests
    {
        [Test]
        public void ClosesEarly_AndOpensLate()
        {
            var p = new PinchLatch();
            Assert.IsFalse(p.Update(0.060f, -1f, false, 0f));
            Assert.IsFalse(p.Update(0.048f, -1f, false, 0.1f), "entre les deux seuils, on ne pince pas encore");
            Assert.IsTrue(p.Update(0.040f, -1f, false, 0.2f));
            Assert.IsTrue(p.Update(0.050f, -1f, false, 0.3f), "un tremblement ne lâche pas");
            Assert.IsFalse(p.Update(0.058f, -1f, false, 0.4f));
        }

        [Test]
        public void SystemValueStuckAtSeventyPercent_IsAPinch()
        {
            var p = new PinchLatch();
            Assert.IsTrue(p.Update(0.045f, 0.70f, false, 0f));
            Assert.IsTrue(p.Update(0.056f, 0.40f, false, 0.1f));
            Assert.IsFalse(p.Update(0.056f, 0.30f, false, 0.2f));
        }

        [Test]
        public void SpreadFingers_NeverPinch()
        {
            var p = new PinchLatch();
            Assert.IsFalse(p.Update(0.09f, 1f, true, 0f));
        }

        [Test]
        public void LostHand_HoldsThePinchBriefly()
        {
            var p = new PinchLatch();
            p.Update(0.03f, -1f, false, 1f);
            Assert.IsTrue(p.Lost(1.1f));
            Assert.IsFalse(p.Lost(1.3f));
            p.Update(0.08f, -1f, false, 2f);
            Assert.IsFalse(p.Lost(2.05f), "main ouverte : rien à tenir");
        }

        [TestCase("<HandInteraction>{LeftHand}/graspValue", true)]
        [TestCase("<XRHandDevice>{RightHand}/pinchValue", true)]
        [TestCase("<MetaAimHand>{LeftHand}/indexPressed", false)]
        [TestCase("<XRController>{LeftHand}/triggerPressed", false)]
        [TestCase(null, false)]
        public void OnlyRawHandBindingsAreMuted(string path, bool raw) => Assert.AreEqual(raw, PicoAimHands.IsRawHand(path));
    }
}
