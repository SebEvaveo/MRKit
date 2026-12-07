using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// semi-remorque articulée : en Play, les pièces de la remorque (caisse, châssis, livrée) sont
    /// rattachées à un pivot posé sur la sellette, orienté chaque image selon le cap de remorque calculé par
    /// PathMover (cinématique de remorque : traînée en marche avant, guidée en marche arrière) et incliné selon le
    /// sol entre la sellette et les essieux de remorque (rampes de quai).
    /// La racine du camion est la sellette. En Editor, la remorque reste dans l'axe. Rien n'est enregistré.
    /// </summary>
    public class TrailerHitch : MonoBehaviour
    {
        [Tooltip("Enfants directs du camion qui appartiennent à la remorque, rattachés en Play à un pivot sur la sellette " +
                 "(par nom : la livrée est reconstruite par son propre menu). 01a : HighDetailed + Trailer_LOD0/1 ; " +
                 "01b (LOD Builder) : TrucksTrailer_Trailer.")]
        public string[] trailerParts = { "HighDetailed", "Trailer_LOD0", "Trailer_LOD1", "TrucksTrailer_Trailer", "LOOK_Livery" };
        [Tooltip("Sellette (pivot d'attelage), repère local du camion.")] public Vector3 kingpin;
        [Tooltip("Avant du camion, repère local.")] public Vector3 forward = Vector3.forward;

        Transform pivot;
        PathMover mover;

        void Start()
        {
            mover = GetComponent<PathMover>();
            pivot = new GameObject("Trailer_Pivot") { hideFlags = HideFlags.DontSave }.transform;
            pivot.SetParent(transform, false);
            pivot.position = transform.TransformPoint(kingpin);
            // même orientation que le camion (cap, pente, orientation du modèle) : les pièces gardent leur pose relative
            pivot.rotation = transform.rotation;
            foreach (var n in trailerParts) { var p = transform.Find(n); if (p) p.SetParent(pivot, true); }
        }

        // PathMover pose le camion en Update ; la remorque est recalée ensuite
        void LateUpdate()
        {
            if (!pivot || !mover || float.IsNaN(mover.TrailerYaw)) return;
            pivot.position = transform.TransformPoint(kingpin);
            // cap et inclinaison de remorque : repère du parent, même convention que le véhicule (PathMover.ApplyPose)
            var rot = transform.parent ? transform.parent.rotation : Quaternion.identity;
            pivot.rotation = rot * Quaternion.Euler(0f, mover.TrailerYaw, 0f) * Quaternion.Euler(-mover.TrailerPitch, 0f, 0f)
                           * Quaternion.Euler(0f, mover.modelYaw, 0f) * Quaternion.Euler(mover.modelEuler);
        }
    }
}
