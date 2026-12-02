using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// The world ray an XR interactor acts along, the same for every panel and every XP. The project's rig has a
    /// NearFarInteractor (far ray + near zone), a poke (finger) and a gaze.
    ///  - Far (NearFarInteractor not in its Near region): from the caster's origin ALONG ITS FORWARD — the direction
    ///    the hand aims. Never towards <c>rayEndPoint</c>: the far caster is a cone cast, its end point snaps from one
    ///    collider to the next (and sticks to the attach point while selecting), so aiming at it made rays jump.
    ///  - Touch (poke, NearFar in Near, other): a vertical ray dropped from <see cref="NearLift"/> above the attach
    ///    point, so "point touched = origin + direction × NearLift".
    /// </summary>
    public static class MRInteractorRay
    {
        /// <summary>A touch is a vertical ray started this high above the finger.</summary>
        public const float NearLift = 0.5f;

        /// <summary>True when this interactor currently acts at a distance (far ray), false for a touch.</summary>
        public static bool IsFar(IXRInteractor interactor) =>
            interactor is NearFarInteractor nearFar && nearFar.selectionRegion.Value != NearFarInteractor.Region.Near;

        public static bool TryGet(IXRInteractor interactor, IXRInteractable target, Vector3 down, out Ray ray) =>
            TryGet(interactor, target, down, IsFar(interactor), out ray);

        /// <summary>Same, with the far / touch mode decided by the caller (e.g. remembered when the gesture began).</summary>
        public static bool TryGet(IXRInteractor interactor, IXRInteractable target, Vector3 down, bool far, out Ray ray)
        {
            ray = default;
            if (interactor == null || (interactor is Object o && o == null)) return false;
            if (far && interactor is NearFarInteractor nearFar)
            {
                var caster = nearFar.farInteractionCaster;
                var origin = caster != null && caster.castOrigin != null ? caster.castOrigin : nearFar.transform;
                ray = new Ray(origin.position, origin.forward);
                return true;
            }
            var attach = interactor.GetAttachTransform(target);
            var point = attach != null ? attach.position : interactor.transform.position;
            ray = Touch(point, down);
            return true;
        }

        /// <summary>The vertical touch ray for a fingertip at <paramref name="point"/>.</summary>
        public static Ray Touch(Vector3 point, Vector3 down)
        {
            down = down.sqrMagnitude > 1e-8f ? down.normalized : Vector3.down;
            return new Ray(point - down * NearLift, down);
        }
    }
}
