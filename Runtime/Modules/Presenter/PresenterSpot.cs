using System;
using UnityEngine;

namespace Evaveo.MRKit.Presenter
{
    /// <summary>Bord de la table dans le repère du plateau. <see cref="Presenter"/> = côté -Z (bord pincé à la colocalisation).</summary>
    public enum TableEdge { Presenter, Opposite, Left, Right }

    /// <summary>
    /// Où se tient le personnage : un bord de la table, une position le long de ce bord (-1 = coin de gauche vu de
    /// l'extérieur face à la table, 0 = milieu, 1 = coin de droite) et un recul hors de la table (m).
    /// </summary>
    [Serializable]
    public struct PresenterSpot
    {
        [Tooltip("Bord de la table. Présentateur = bord pincé à la colocalisation (côté -Z du plateau).")]
        public TableEdge edge;
        [Tooltip("Le long du bord : -1 coin de gauche, 0 milieu, 1 coin de droite (vu de l'extérieur, face à la table).")]
        [Range(-1f, 1f)] public float along;
        [Tooltip("Recul hors du bord de la table (m).")]
        public float outside;

        public PresenterSpot(TableEdge edge, float along = 0f, float outside = 0.35f)
        {
            this.edge = edge;
            this.along = along;
            this.outside = outside;
        }

        public static PresenterSpot Default => new PresenterSpot(TableEdge.Presenter, 0.6f, 0.35f);
    }

    /// <summary>Place du présentateur autour de la table (logique pure, testée).</summary>
    public static class PresenterLayout
    {
        /// <summary>Table supposée quand rien n'est scanné : 1,2 × 0,8 m centrée sur le plateau.</summary>
        public static readonly Rect DefaultTop = new Rect(-0.6f, -0.4f, 1.2f, 0.8f);

        /// <summary>
        /// Position (x, z dans le repère du plateau) d'un point autour de <paramref name="top"/>, et cap
        /// <paramref name="yaw"/> (degrés autour de Y, 0 = +Z) qui fait face à la table.
        /// </summary>
        public static Vector2 Position(Rect top, PresenterSpot spot, out float yaw)
        {
            float a = Mathf.Clamp(spot.along, -1f, 1f), o = Mathf.Max(0f, spot.outside);
            Vector2 c = top.center, h = top.size * 0.5f;
            // Face à la table depuis l'extérieur : « gauche » = direction left ; position = centre du bord - a * left.
            switch (spot.edge)
            {
                case TableEdge.Opposite: // regarde -Z, gauche = +X
                    yaw = 180f;
                    return new Vector2(c.x - a * h.x, top.yMax + o);
                case TableEdge.Left:     // bord -X, regarde +X, gauche = +Z
                    yaw = 90f;
                    return new Vector2(top.xMin - o, c.y - a * h.y);
                case TableEdge.Right:    // bord +X, regarde -X, gauche = -Z
                    yaw = -90f;
                    return new Vector2(top.xMax + o, c.y + a * h.y);
                default:                 // bord du présentateur (-Z), regarde +Z, gauche = -X
                    yaw = 0f;
                    return new Vector2(c.x + a * h.x, top.yMin - o);
            }
        }

        /// <summary>Cap (degrés autour de Y, 0 = +Z) pour regarder de <paramref name="from"/> vers <paramref name="to"/> (plan XZ).</summary>
        public static float YawTowards(Vector2 from, Vector2 to)
        {
            var d = to - from;
            return d.sqrMagnitude < 1e-8f ? 0f : Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Visèmes SAPI (Windows, 0..21) vers les 15 visèmes Meta/Oculus d'Evabox (sil, PP, FF, TH, DD, kk, CH, SS, nn,
        /// RR, aa, E, ih, oh, ou). Sert à convertir les anciennes pistes « ms;visème;durée » (GauloisParle).
        /// </summary>
        public static readonly int[] SapiToOculus =
        {
            0,  // 0 silence
            10, // 1 ae ax ah -> aa
            10, // 2 aa -> aa
            13, // 3 ao -> oh
            11, // 4 ey eh uh -> E
            9,  // 5 er -> RR
            12, // 6 y iy ih ix -> ih
            14, // 7 w uw -> ou
            13, // 8 ow -> oh
            10, // 9 aw -> aa
            13, // 10 oy -> oh
            10, // 11 ay -> aa
            0,  // 12 h -> sil
            9,  // 13 r -> RR
            8,  // 14 l -> nn
            7,  // 15 s z -> SS
            6,  // 16 sh ch jh zh -> CH
            3,  // 17 th dh -> TH
            2,  // 18 f v -> FF
            4,  // 19 d t n -> DD
            5,  // 20 k g ng -> kk
            1,  // 21 p b m -> PP
        };
    }
}
