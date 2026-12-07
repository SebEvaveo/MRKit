using System;
using UnityEngine;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Mesure d'un plateau pour y attacher des panneaux (<see cref="MRPanelAnchor"/>) : emprise de ses modèles dans le
    /// repère de son cap, et bord le plus proche du visiteur. Tout est en mètres, dans le repère du cap du plateau
    /// (origine : le plateau), comme les décalages de <see cref="MRPanelAnchor.Attach"/>.
    /// </summary>
    public readonly struct MRBoardFrame
    {
        /// <summary>Milieu du bord côté visiteur, à la hauteur du haut des modèles.</summary>
        public readonly Vector3 Edge;
        /// <summary>Direction du plateau vers le visiteur (±x ou ±z).</summary>
        public readonly Vector3 Side;
        /// <summary>Le long du bord, vers la droite du visiteur qui regarde le plateau.</summary>
        public readonly Vector3 Along;
        /// <summary>Demi-longueur du bord.</summary>
        public readonly float HalfWidth;
        /// <summary>Centre de l'emprise, à la hauteur du haut des modèles.</summary>
        public readonly Vector3 Center;
        /// <summary>Bas de l'emprise (hauteur du plus bas des modèles).</summary>
        public readonly float Bottom;
        /// <summary>Demi-taille de l'emprise : x et z du repère du cap.</summary>
        public readonly Vector2 HalfSize;

        MRBoardFrame(Vector3 edge, Vector3 side, Vector3 along, float halfWidth, Vector3 center, float bottom, Vector2 halfSize)
        {
            Center = center;
            Bottom = bottom;
            HalfSize = halfSize;
            Edge = edge;
            Side = side;
            Along = along;
            HalfWidth = halfWidth;
        }

        /// <summary>Point au bord : <paramref name="along"/> en fraction de la demi-longueur, marge et hauteur en mètres.</summary>
        /// <summary>Rotation (repère du cap) d'un panneau posé au bord, face au visiteur, incliné comme un pupitre.</summary>
        public Quaternion EdgeRotation(float tilt) => Quaternion.LookRotation(-Side, Vector3.up) * Quaternion.Euler(tilt, 0f, 0f);

        public Vector3 At(float along, float margin, float height) => Edge + Along * (along * HalfWidth) + Side * margin + Vector3.up * height;

        /// <summary>
        /// Mesure <paramref name="board"/> (renderers de ses enfants, sauf ceux que <paramref name="skip"/> écarte) vue
        /// depuis <paramref name="head"/> (null : côté -z).
        /// </summary>
        public static MRBoardFrame Measure(Transform board, Vector3? head, Func<Renderer, bool> skip = null)
        {
            var inv = Quaternion.Inverse(MRPanelPlacement.Yaw(board.rotation));
            var min = Vector3.positiveInfinity;
            var max = Vector3.negativeInfinity;
            foreach (var r in board.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || (skip != null && skip(r))) continue;
                // Bornes locales du renderer, coins passés au monde : la boîte monde (r.bounds) d'un plateau tourné de
                // 45° est gonflée de 40 % et poussait les panneaux loin de la maquette.
                var b = r.localBounds;
                var t = r.transform;
                for (var i = 0; i < 8; i++)
                {
                    var corner = t.TransformPoint(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    var local = inv * (corner - board.position);
                    min = Vector3.Min(min, local);
                    max = Vector3.Max(max, local);
                }
            }
            if (float.IsInfinity(min.x))
            {
                min = new Vector3(-0.3f, 0f, -0.3f);
                max = new Vector3(0.3f, 0.1f, 0.3f);
            }
            return FromBounds(min, max, head.HasValue ? inv * (head.Value - board.position) : (Vector3?)null);
        }

        /// <summary>Calcul pur depuis l'emprise (repère du cap) et la tête dans ce repère.</summary>
        public static MRBoardFrame FromBounds(Vector3 min, Vector3 max, Vector3? headLocal)
        {
            var center = (min + max) * 0.5f;
            var half = (max - min) * 0.5f;
            var toHead = headLocal.HasValue ? headLocal.Value - center : Vector3.back;
            toHead.y = 0f;
            Vector3 side;
            if (Mathf.Abs(toHead.x) * half.z > Mathf.Abs(toHead.z) * half.x) side = toHead.x >= 0f ? Vector3.right : Vector3.left;
            else side = toHead.z >= 0f ? Vector3.forward : Vector3.back;
            var along = Vector3.Cross(side, Vector3.up);
            var depth = Mathf.Abs(Vector3.Dot(half, side));
            var width = Mathf.Abs(Vector3.Dot(half, along));
            var top = new Vector3(center.x, max.y, center.z);
            return new MRBoardFrame(top + side * depth, side, along, width, top, min.y, new Vector2(half.x, half.z));
        }
    }
}
