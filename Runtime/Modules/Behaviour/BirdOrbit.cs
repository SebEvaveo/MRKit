using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Vol d'un oiseau en cercle (Kit, 2026-12-08, tiré d'Egypte) : logique pure, testée. Ellipse autour d'un centre,
    /// léger tangage, inclinaison vers l'intérieur du virage. Tout est dans l'espace local du parent (le plateau).
    /// </summary>
    public struct BirdOrbit
    {
        public Vector3 Center;
        public float Radius;
        /// <summary>Aplatissement de l'ellipse (1 = cercle).</summary>
        public float Ellipse;
        public float Height;
        /// <summary>Amplitude du tangage vertical.</summary>
        public float Bob;
        /// <summary>Vitesse angulaire (rad/s), négative = horaire vu de dessus.</summary>
        public float Omega;
        public float StartAngle;
        public float Phase;

        public float AngleAt(float time) => StartAngle + Omega * time;

        public Vector3 PositionAt(float time)
        {
            var a = AngleAt(time);
            return Center + new Vector3(Mathf.Cos(a) * Radius, Height + Bob * Mathf.Sin(a * 2f + Phase), Mathf.Sin(a) * Radius * Ellipse);
        }

        /// <summary>Sens du vol (dérivée de la position).</summary>
        public Vector3 VelocityAt(float time)
        {
            var a = AngleAt(time);
            return new Vector3(-Mathf.Sin(a) * Radius, Bob * 2f * Mathf.Cos(a * 2f + Phase), Mathf.Cos(a) * Radius * Ellipse) * Omega;
        }

        /// <summary>Orientation : avant = sens du vol, penché de <paramref name="bankDegrees"/> vers l'intérieur.</summary>
        public Quaternion RotationAt(float time, float bankDegrees)
        {
            var v = VelocityAt(time);
            if (v.sqrMagnitude < 1e-12f) return Quaternion.identity;
            return Quaternion.LookRotation(v, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sign(Omega) * bankDegrees);
        }
    }
}
