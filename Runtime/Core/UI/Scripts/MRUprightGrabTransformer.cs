using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Moves a grabbed panel (<see cref="MRGrabbablePanel"/>) so that the point the user grabbed stays exactly on the
    /// hand / ray's attach point, while the panel stays upright and turned towards the viewer.
    /// <para>
    /// Done in XRI's own pipeline (a grab transformer runs in every phase XRI moves the object, Update and
    /// before render), never after it: rotating the panel around its centre in <c>LateUpdate</c> swung the grabbed
    /// point (on the bar under the panel) ~6 cm off the laser, and XRI moved it back before rendering — two placements
    /// fighting every frame. Here rotation and position are one pose: rotation first, then the position that puts the
    /// grabbed point back on the attach point.
    /// </para>
    /// </summary>
    public sealed class MRUprightGrabTransformer : XRBaseGrabTransformer
    {
        /// <summary>The grabbed point, in the panel's local space, captured on grab.</summary>
        Vector3 m_LocalGrabPoint;

        public override void OnGrab(XRGrabInteractable grabInteractable)
        {
            base.OnGrab(grabInteractable);
            if (grabInteractable.interactorsSelecting.Count == 0)
                return;
            var interactor = grabInteractable.interactorsSelecting[0];
            // Far grab: the attach point sits where the ray hit the panel; near grab: on the hand.
            m_LocalGrabPoint = grabInteractable.transform.InverseTransformPoint(interactor.GetAttachTransform(grabInteractable).position);
        }

        public override void Process(XRGrabInteractable grabInteractable, XRInteractionUpdateOrder.UpdatePhase updatePhase,
            ref Pose targetPose, ref Vector3 localScale)
        {
            if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic &&
                updatePhase != XRInteractionUpdateOrder.UpdatePhase.OnBeforeRender &&
                updatePhase != XRInteractionUpdateOrder.UpdatePhase.Fixed)
                return;
            if (grabInteractable.interactorsSelecting.Count == 0)
                return;

            var attach = grabInteractable.interactorsSelecting[0].GetAttachTransform(grabInteractable).position;
            var rotation = targetPose.rotation;
            var camera = MRButtonPanel.ResolveCamera();   // The MR rig tags no MainCamera.
            if (camera != null)
            {
                var away = attach - camera.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude > 1e-6f)
                    rotation = Quaternion.LookRotation(away, Vector3.up);
            }
            targetPose.rotation = rotation;
            targetPose.position = attach - rotation * Vector3.Scale(m_LocalGrabPoint, localScale);
        }
    }
}
