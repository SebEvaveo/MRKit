using NUnit.Framework;

namespace Evaveo.MRKit.Lighting.Tests
{
    public sealed class SolarPositionTests
    {
        // Gizeh vers 2500 av. J.-C. (DirectionArtistique.md d'Egypte, §6)
        const double k_Lat = 29.98, k_Obl = 23.98;
        const double k_Equinox = 81, k_Summer = 172, k_Winter = 355;

        [Test]
        public void EquinoxNoonIsDueSouthAtNinetyMinusLatitude()
        {
            SolarPosition.Compute(30, k_Equinox, 12, k_Obl, out var elev, out var az);
            Assert.That(elev, Is.EqualTo(60).Within(0.01));
            Assert.That(az, Is.EqualTo(180).Within(0.01));
        }

        [Test]
        public void EquinoxSunRisesDueEastAtSix()
        {
            SolarPosition.Compute(30, k_Equinox, 6, k_Obl, out var elev, out var az);
            Assert.That(elev, Is.EqualTo(0).Within(0.01));
            Assert.That(az, Is.EqualTo(90).Within(0.01));
            Assert.That(SolarPosition.SunriseHour(30, k_Equinox, k_Obl), Is.EqualTo(6).Within(0.001));
        }

        [Test]
        public void GizaNoonHeightsMatchTheArtDirectionTable()
        {
            SolarPosition.Compute(k_Lat, k_Summer, 12, k_Obl, out var summer, out _);
            SolarPosition.Compute(k_Lat, k_Winter, 12, k_Obl, out var winter, out _);
            Assert.That(summer, Is.EqualTo(84.0).Within(0.1));
            Assert.That(winter, Is.EqualTo(36.0).Within(0.1));
        }

        [Test]
        public void GizaSummerSunriseIsAtFiveInTheNorthEast()
        {
            double rise = SolarPosition.SunriseHour(k_Lat, k_Summer, k_Obl);
            Assert.That(rise, Is.EqualTo(5.0).Within(0.05));
            SolarPosition.Compute(k_Lat, k_Summer, rise, k_Obl, out var elev, out var az);
            Assert.That(elev, Is.EqualTo(0).Within(0.01));
            Assert.That(az, Is.EqualTo(62).Within(0.5));
        }

        [Test]
        public void MorningIsEastAfternoonIsWest()
        {
            SolarPosition.Compute(k_Lat, 32, 9, k_Obl, out _, out var morning);
            SolarPosition.Compute(k_Lat, 32, 15, k_Obl, out _, out var afternoon);
            Assert.That(morning, Is.InRange(90.0, 180.0));
            Assert.That(afternoon, Is.InRange(180.0, 270.0));
            Assert.That(morning + afternoon, Is.EqualTo(360).Within(0.01));   // symétrique autour du méridien
        }

        [Test]
        public void MidnightIsBelowTheHorizon()
        {
            SolarPosition.Compute(k_Lat, 32, 0, k_Obl, out var elev, out var az);
            Assert.That(elev, Is.LessThan(-40));
            Assert.That(az, Is.EqualTo(0).Within(0.01).Or.EqualTo(360).Within(0.01));
        }

        [Test]
        public void DirectionIsUnitWithUpEqualToSinElevation()
        {
            var d = SolarPosition.Direction(30, 90);
            Assert.That(d.magnitude, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(d.y, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(d.x, Is.GreaterThan(0.8f));                         // azimut 90 = est = +x
            Assert.That(SolarPosition.Direction(0, 0).z, Is.EqualTo(1f).Within(1e-5f));   // azimut 0 = nord = +z
        }

        [Test]
        public void WrapHourStaysInADay()
        {
            Assert.That(SolarPosition.WrapHour(25f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(SolarPosition.WrapHour(-1f), Is.EqualTo(23f).Within(1e-5f));
            Assert.That(SolarPosition.WrapHour(12f), Is.EqualTo(12f).Within(1e-5f));
        }
    }
}
