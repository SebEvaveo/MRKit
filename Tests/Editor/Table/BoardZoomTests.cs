using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    public sealed class BoardZoomTests
    {
        static BoardZoom Make()
        {
            var z = new BoardZoom(0.8, 0.6, 1.0, 6.0, 1.5, 0.5);
            z.SetContentBounds(-0.8, 0.8, -0.6, 0.6);   // maquette = fenetre au repos
            return z;
        }

        [Test]
        public void StartsAtMinZoomCentred()
        {
            var z = Make();
            Assert.AreEqual(1.0, z.Zoom, 1e-9);
            Assert.AreEqual(0.0, z.FocusX, 1e-9);
            Assert.IsFalse(z.IsZoomed);
        }

        [Test]
        public void ZoomStepsAndClampsToBounds()
        {
            var z = Make();
            z.ZoomIn();
            Assert.AreEqual(1.5, z.Zoom, 1e-9);
            for (int i = 0; i < 20; i++) z.ZoomIn();
            Assert.AreEqual(6.0, z.Zoom, 1e-9);
            for (int i = 0; i < 20; i++) z.ZoomOut();
            Assert.AreEqual(1.0, z.Zoom, 1e-9);
        }

        [Test]
        public void PanIsBlockedAtMinZoom()
        {
            var z = Make();
            z.Pan(1, 1);
            Assert.AreEqual(0.0, z.FocusX, 1e-9);
            Assert.AreEqual(0.0, z.FocusZ, 1e-9);
        }

        [Test]
        public void PanNeverShowsEmptyTable()
        {
            var z = Make();
            z.SetZoom(2.0);
            for (int i = 0; i < 50; i++) z.Pan(1, -1);
            // bord droit de la fenetre = bord droit de la maquette
            Assert.AreEqual(0.8, z.FocusX + 0.8 / z.Zoom, 1e-9);
            Assert.AreEqual(-0.6, z.FocusZ - 0.6 / z.Zoom, 1e-9);
        }

        [Test]
        public void PanStepIsFractionOfVisibleHalfWindow()
        {
            var z = Make();
            z.SetZoom(4.0);
            z.Pan(1, 0);
            Assert.AreEqual(0.5 * 0.8 / 4.0, z.FocusX, 1e-9);
        }

        [Test]
        public void ZoomingOutPullsFocusBackInside()
        {
            var z = Make();
            z.SetZoom(6.0);
            for (int i = 0; i < 50; i++) z.Pan(1, 0);
            z.SetZoom(1.5);
            Assert.LessOrEqual(z.FocusX + 0.8 / z.Zoom, 0.8 + 1e-9);
        }

        [Test]
        public void ToWindowMapsFocusToCentre()
        {
            var z = Make();
            z.SetZoom(3.0);
            z.SetFocus(0.3, -0.2);
            var (x, w) = z.ToWindow(z.FocusX, z.FocusZ);
            Assert.AreEqual(0.0, x, 1e-9);
            Assert.AreEqual(0.0, w, 1e-9);
            var (x2, _) = z.ToWindow(z.FocusX + 0.1, 0);
            Assert.AreEqual(0.3, x2, 1e-9);
        }

        [Test]
        public void ResetReturnsToRest()
        {
            var z = Make();
            z.SetZoom(3.0); z.Pan(1, 1);
            z.Reset();
            Assert.AreEqual(1.0, z.Zoom, 1e-9);
            Assert.AreEqual(0.0, z.FocusX, 1e-9);
            Assert.AreEqual(0.0, z.FocusZ, 1e-9);
        }

        [Test]
        public void ContentLargerThanWindowCanPanAtRest()
        {
            var z = new BoardZoom(0.5, 0.5);
            z.SetContentBounds(-1.0, 1.0, -0.5, 0.5);
            z.Pan(1, 0);
            Assert.Greater(z.FocusX, 0.0);
        }

        [Test]
        public void PanByFollowsTheHand()
        {
            var z = Make();
            z.SetZoom(2.0);
            var (x0, _) = z.ToWindow(0.1, 0.0);
            z.PanBy(0.05, 0.0);
            var (x1, _) = z.ToWindow(0.1, 0.0);
            Assert.AreEqual(0.05, x1 - x0, 1e-9);
        }

        [Test]
        public void ZoomAtKeepsPivotFixed()
        {
            var z = Make();
            z.SetZoom(2.0);
            z.SetFocus(0.1, 0.05);
            double wx = 0.2, wz = -0.1;
            double qx = z.FocusX + wx / z.Zoom, qz = z.FocusZ + wz / z.Zoom;   // point de la maquette sous le pivot
            z.ZoomAt(3.0, wx, wz);
            var (x, w) = z.ToWindow(qx, qz);
            Assert.AreEqual(wx, x, 1e-9);
            Assert.AreEqual(wz, w, 1e-9);
        }

        [Test]
        public void ZoomAtRespectsBounds()
        {
            var z = Make();
            z.ZoomAt(100.0, 0.3, 0.2);
            Assert.AreEqual(6.0, z.Zoom, 1e-9);
            z.ZoomAt(0.01, 0.3, 0.2);
            Assert.AreEqual(1.0, z.Zoom, 1e-9);
            Assert.AreEqual(0.0, z.FocusX, 1e-9);
        }
    }
}
