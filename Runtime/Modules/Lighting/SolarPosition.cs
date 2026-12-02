using System;
using UnityEngine;

namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Position du soleil (logique pure, testée) : hauteur et azimut pour une latitude, un jour de l'année et une heure
    /// solaire locale. Déclinaison de Cooper (précision ≈ 1°, largement assez pour une maquette) ; l'obliquité est un
    /// paramètre (23,44° aujourd'hui, ≈ 23,98° vers 2500 av. J.-C.).
    /// <para>Repère local : x = est, y = haut, z = nord. Azimut compté depuis le nord, dans le sens horaire (est = 90°).</para>
    /// </summary>
    public static class SolarPosition
    {
        /// <summary>Obliquité de l'écliptique aujourd'hui (degrés).</summary>
        public const float PresentObliquity = 23.44f;

        const double k_Deg = Math.PI / 180.0;

        /// <summary>Déclinaison du soleil (degrés) au jour <paramref name="dayOfYear"/> (1 = 1er janvier).</summary>
        public static double Declination(double dayOfYear, double obliquityDeg)
            => obliquityDeg * Math.Sin(2.0 * Math.PI * (284.0 + dayOfYear) / 365.0);

        /// <summary>
        /// Hauteur (degrés, négative sous l'horizon) et azimut (degrés depuis le nord, sens horaire, 0..360) du soleil.
        /// <paramref name="solarHour"/> = heure solaire locale (12 = soleil au méridien).
        /// </summary>
        public static void Compute(double latitudeDeg, double dayOfYear, double solarHour, double obliquityDeg,
                                   out double elevationDeg, out double azimuthDeg)
        {
            double phi = latitudeDeg * k_Deg;
            double dec = Declination(dayOfYear, obliquityDeg) * k_Deg;
            double h = (solarHour - 12.0) * 15.0 * k_Deg;
            double east = -Math.Cos(dec) * Math.Sin(h);
            double north = Math.Sin(dec) * Math.Cos(phi) - Math.Cos(dec) * Math.Cos(h) * Math.Sin(phi);
            double up = Math.Sin(dec) * Math.Sin(phi) + Math.Cos(dec) * Math.Cos(h) * Math.Cos(phi);
            elevationDeg = Math.Asin(Math.Max(-1.0, Math.Min(1.0, up))) / k_Deg;
            azimuthDeg = Math.Atan2(east, north) / k_Deg;
            if (azimuthDeg < 0.0)
                azimuthDeg += 360.0;
        }

        /// <summary>Heure solaire du lever (le coucher est 24 − lever) ; NaN si le soleil ne se lève ou ne se couche pas.</summary>
        public static double SunriseHour(double latitudeDeg, double dayOfYear, double obliquityDeg)
        {
            double c = -Math.Tan(latitudeDeg * k_Deg) * Math.Tan(Declination(dayOfYear, obliquityDeg) * k_Deg);
            if (c < -1.0 || c > 1.0)
                return double.NaN;
            return 12.0 - Math.Acos(c) / k_Deg / 15.0;
        }

        /// <summary>Direction vers un astre (unitaire), repère local x est, y haut, z nord.</summary>
        public static Vector3 Direction(double elevationDeg, double azimuthDeg)
        {
            double e = elevationDeg * k_Deg, a = azimuthDeg * k_Deg;
            return new Vector3((float)(Math.Cos(e) * Math.Sin(a)), (float)Math.Sin(e), (float)(Math.Cos(e) * Math.Cos(a)));
        }

        /// <summary>Heure ramenée dans [0, 24[.</summary>
        public static float WrapHour(float hour)
        {
            hour %= 24f;
            return hour < 0f ? hour + 24f : hour;
        }
    }
}
