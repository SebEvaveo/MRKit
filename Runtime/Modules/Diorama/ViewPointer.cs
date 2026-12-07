using UnityEngine;
using UnityEngine.InputSystem;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// pointage souris commun aux éléments d'UI 3D (point d'intérêt, bouton) : rayon depuis la caméra
    /// sous le curseur, testé contre un collider. En XR, la sélection passe par un XRSimpleInteractable.
    /// </summary>
    public static class ViewPointer
    {
        /// Souris ignorée (tournage vidéo : le curseur sur la Game view ne doit rien déclencher).
        public static bool Suspended;

        /// Le curseur survole-t-il ce collider ? <paramref name="pressed"/> : clic gauche à cette image.
        public static bool Hover(Camera cam, Collider target, out bool pressed)
        {
            pressed = false;
            if (Suspended) return false;
            var mouse = Mouse.current;
            if (mouse == null || !cam || !target || !target.enabled || !target.gameObject.activeInHierarchy) return false;
            var ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            if (!target.Raycast(ray, out _, 1000f)) return false;
            pressed = mouse.leftButton.wasPressedThisFrame;
            return true;
        }

        public static Camera Resolve(Camera preferred) => preferred && preferred.isActiveAndEnabled ? preferred : Camera.main;

        /// Rotation qui tourne un plan (face visible vers −Z) vers la caméra, haut = haut du monde.
        public static Quaternion Facing(Vector3 position, Camera cam) =>
            cam ? Quaternion.LookRotation(position - cam.transform.position, Vector3.up) : Quaternion.identity;
    }
}
