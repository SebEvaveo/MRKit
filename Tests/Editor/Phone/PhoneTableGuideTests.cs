using NUnit.Framework;

namespace Evaveo.MRKit.Phone.Tests
{
    public class PhoneTableGuideTests
    {
        static PhoneScanInput Ok(bool plane = false, bool tap = false) =>
            new() { CameraGranted = true, Tracking = true, PlaneFound = plane, Tapped = tap };

        [Test]
        public void Scan_ThenFound_ThenTap_GoesToAdjust_ThenValidate()
        {
            var g = new PhoneTableGuide();
            g.Tick(0.1f, Ok());
            Assert.AreEqual(PhoneGuideState.Scan, g.State);
            Assert.IsTrue(g.ShowSweep);
            g.Tick(0.1f, Ok(plane: true));
            Assert.AreEqual(PhoneGuideState.Found, g.State);
            Assert.AreEqual("phone.found", g.MessageKey);
            g.Tick(0.1f, Ok(plane: true, tap: true));
            Assert.AreEqual(PhoneGuideState.Adjust, g.State);
            Assert.IsTrue(g.ShowValidate);
            g.Validate();
            Assert.AreEqual(PhoneGuideState.Placed, g.State);
            Assert.IsNull(g.MessageKey);
            Assert.IsFalse(g.ShowPlanes);
        }

        [Test]
        public void NoTap_NeverPlaced()
        {
            var g = new PhoneTableGuide();
            for (var i = 0; i < 100; i++)
                g.Tick(1f, Ok(plane: true));
            Assert.AreEqual(PhoneGuideState.Found, g.State);
            g.Validate();
            Assert.AreEqual(PhoneGuideState.Found, g.State, "valider sans pose ne fait rien");
        }

        [Test]
        public void CameraDenied_ShowsSettings_AndRecovers()
        {
            var g = new PhoneTableGuide();
            g.Tick(0.1f, new PhoneScanInput { CameraGranted = false });
            Assert.AreEqual(PhoneGuideState.CameraDenied, g.State);
            Assert.IsTrue(g.ShowSettings);
            g.Tick(0.1f, Ok());
            Assert.AreEqual(PhoneGuideState.Scan, g.State);
        }

        [Test]
        public void Issues_GiveHints()
        {
            var g = new PhoneTableGuide();
            g.Tick(0.1f, new PhoneScanInput { CameraGranted = true, Issue = PhoneScanIssue.TooDark });
            Assert.AreEqual("phone.hint.dark", g.HintKey);
            g.Tick(0.1f, new PhoneScanInput { CameraGranted = true, Tracking = true, Issue = PhoneScanIssue.TooFar });
            Assert.AreEqual("phone.hint.far", g.HintKey);
            g.Tick(0.1f, Ok());
            Assert.IsNull(g.HintKey);
        }

        [Test]
        public void SlowScan_StrongerHint_AndRestart()
        {
            var g = new PhoneTableGuide { SlowAfterSeconds = 20f };
            g.Tick(10f, Ok());
            Assert.IsFalse(g.ShowRestart);
            g.Tick(11f, Ok());
            Assert.AreEqual("phone.hint.slow", g.HintKey);
            Assert.IsTrue(g.ShowRestart);
            g.Restart();
            Assert.IsFalse(g.Slow);
        }

        [Test]
        public void LostAfterPlacement_HidesBoard_UntilTrackingBack()
        {
            var g = new PhoneTableGuide { LostAfterSeconds = 0.5f };
            g.Tick(0.1f, Ok(plane: true, tap: true));
            g.Validate();
            g.Tick(0.2f, new PhoneScanInput { CameraGranted = true });
            Assert.AreEqual(PhoneGuideState.Placed, g.State, "un raté bref ne cache rien");
            g.Tick(0.4f, new PhoneScanInput { CameraGranted = true });
            Assert.AreEqual(PhoneGuideState.Lost, g.State);
            Assert.IsTrue(g.HideBoard);
            Assert.AreEqual("phone.lost", g.MessageKey);
            g.Tick(0.1f, Ok());
            Assert.AreEqual(PhoneGuideState.Placed, g.State);
            Assert.IsFalse(g.HideBoard);
        }
    }
}
