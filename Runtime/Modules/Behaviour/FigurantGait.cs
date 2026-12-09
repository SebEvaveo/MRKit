using UnityEngine;

namespace Evaveo.MRKit.Behaviour
{
    /// <summary>
    /// Allure d'un figurant sans squelette (Kit, 2026-12-08) : rebond, roulis et inclinaison d'un modèle rigide qui marche
    /// ou attend. Logique pure (testée) ; <see cref="FigurantWalker"/> l'applique à un transform. Toutes les longueurs
    /// sont en part de la hauteur du figurant, l'allure ne dépend donc pas de l'échelle du plateau.
    /// <para>
    /// La phase de pas compte les pas : un pas entier = un rebond complet, et le roulis change de côté à chaque pas
    /// (le poids passe d'une jambe à l'autre).
    /// </para>
    /// </summary>
    public struct FigurantGait
    {
        /// <summary>Longueur d'un pas, en part de la hauteur (≈ 0,4 chez l'humain).</summary>
        public float Stride;
        /// <summary>Hauteur du rebond à chaque pas, en part de la hauteur.</summary>
        public float Bob;
        /// <summary>Roulis gauche / droite à chaque pas (degrés).</summary>
        public float Sway;
        /// <summary>Inclinaison vers l'avant en marche (degrés).</summary>
        public float Lean;
        /// <summary>Respiration à l'arrêt : amplitude en part de la hauteur, période en secondes.</summary>
        public float Breath, BreathPeriod;

        public static FigurantGait Default => new FigurantGait
        {
            Stride = 0.4f, Bob = 0.025f, Sway = 4f, Lean = 3f, Breath = 0.004f, BreathPeriod = 3.5f,
        };

        /// <summary>Pas par seconde pour une vitesse donnée (hauteurs par seconde).</summary>
        public float StepRate(float speed) => Stride > 0f ? Mathf.Max(0f, speed) / Stride : 0f;

        /// <summary>
        /// Pose relative à la pose de repos. <paramref name="walk"/> = 0 à l'arrêt, 1 en pleine marche (mélange) ;
        /// <paramref name="time"/> sert à la respiration. Rebond en part de la hauteur, angles en degrés.
        /// </summary>
        public (float lift, float roll, float pitch) Pose(float stepPhase, float walk, float time)
        {
            walk = Mathf.Clamp01(walk);
            var step = 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * stepPhase));                 // 0 au contact, 1 au milieu du pas
            var breath = BreathPeriod > 0f ? 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * time / BreathPeriod)) : 0f;
            var lift = walk * Bob * step + (1f - walk) * Breath * breath;
            var roll = walk * Sway * Mathf.Sin(Mathf.PI * stepPhase);                      // change de signe à chaque pas
            var pitch = walk * Lean;
            return (lift, roll, pitch);
        }
    }
}
