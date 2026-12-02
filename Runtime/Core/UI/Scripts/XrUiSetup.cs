using Evaveo.MRKit.Core;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Scene set-up every XP needs before its UI can be pointed at, and the headset camera lookup.
    /// Ported from <c>Assets/Sandbox</c> (<c>SandboxBootstrap</c>, <c>FloatingPanel</c>) so XPs no longer
    /// depend on the Sandbox folder.
    /// </summary>
    public static class XrUiSetup
    {
        /// <summary>
        /// Makes sure the scene has an enabled <see cref="EventSystem"/> with an enabled
        /// <see cref="XRUIInputModule"/>. The project rig ships that module disabled: a disabled module
        /// leaves <c>EventSystem.currentInputModule</c> null, and then nothing is clickable.
        /// </summary>
        public static void EnsureEventSystem(Transform parent)
        {
            var existing = Object.FindAnyObjectByType<EventSystem>();
            if (existing == null)
            {
                var go = new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
                go.transform.SetParent(parent, false);
                SandboxLog.Info("created an EventSystem with XRUIInputModule");
                return;
            }

            existing.enabled = true;
            var module = existing.GetComponent<XRUIInputModule>();
            if (module == null)
            {
                existing.gameObject.AddComponent<XRUIInputModule>();
                SandboxLog.Info("added the missing XRUIInputModule");
                return;
            }

            if (module.enabled)
                return;

            module.enabled = true;
            SandboxLog.Ok("XRUIInputModule was DISABLED -- enabled it");
        }

        /// <summary>
        /// Switches far casting on for every Near-Far interactor. The MR rig ships them with
        /// <c>enableFarCasting = false</c> (tabletop UI is poked), which leaves a panel a metre away unreachable.
        /// </summary>
        public static void EnableFarPointing()
        {
            var interactors = Object.FindObjectsByType<NearFarInteractor>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (interactors.Length == 0)
            {
                SandboxLog.Warn("no NearFarInteractor in the scene -- pointing will not work");
                return;
            }

            var switchedOn = 0;
            foreach (var interactor in interactors)
            {
                if (interactor.enableFarCasting)
                    continue;
                interactor.enableFarCasting = true;
                switchedOn++;
            }

            SandboxLog.Ok($"{interactors.Length} Near-Far interactors found, far casting enabled on {switchedOn}");
        }

        /// <summary>
        /// Precise far pointing (Scenographie): far casting on, the grab attach stays on the aimed point instead of the
        /// interactable's centre, the laser no longer snaps to that centre while selecting, and the far caster is an
        /// exact ray (<paramref name="coneAngle"/> &lt;= 0) or a cone of that angle.
        /// </summary>
        public static void EnableFarPointing(float coneAngle)
        {
            foreach (var i in Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                i.enableFarCasting = true;
                i.farAttachMode = InteractorFarAttachMode.Far;
                foreach (var line in i.GetComponentsInChildren<CurveVisualController>(true))
                    line.snapToSelectedAttachIfAvailable = false;
                if (i.farInteractionCaster is not CurveInteractionCaster curve)
                    continue;
                if (coneAngle <= 0f)
                {
                    curve.hitDetectionType = CurveInteractionCaster.HitDetectionType.Raycast;
                }
                else
                {
                    curve.hitDetectionType = CurveInteractionCaster.HitDetectionType.ConeCast;
                    curve.coneCastAngle = coneAngle;
                }
            }
        }

        /// <summary>
        /// True once the head has a real pose (not the identity the runtime reports before tracking starts), or after
        /// <paramref name="graceSeconds"/> since the scene loaded: the moment to put panels up in front of the player.
        /// </summary>
        public static bool HeadReady(Camera camera, float graceSeconds = 3f)
        {
            if (camera == null)
                return false;
            var pose = camera.transform;
            var tracked = pose.position.sqrMagnitude > 0.0001f || Quaternion.Angle(pose.rotation, Quaternion.identity) > 0.5f;
            return tracked || Time.timeSinceLevelLoad >= graceSeconds;
        }

        /// <summary>
        /// Instantiates a panel prefab (PF_MRButtonPanel) and returns its <see cref="MRButtonPanel"/> placed at
        /// <paramref name="distance"/> / <paramref name="side"/>; null (logged, nothing left behind) when it cannot.
        /// </summary>
        public static MRButtonPanel SpawnPanel(GameObject prefab, string name, float distance, float side = 0f, string owner = "xp")
        {
            if (prefab == null)
            {
                SandboxLog.Error($"{owner}: no panel prefab (PF_MRButtonPanel expected)");
                return null;
            }
            var root = Object.Instantiate(prefab);
            root.name = name;
            var panel = root.GetComponentInChildren<MRButtonPanel>(true);
            if (panel == null)
            {
                SandboxLog.Error($"{owner}: the panel prefab has no MRButtonPanel");
                Object.Destroy(root);
                return null;
            }
            panel.Distance = distance;
            panel.SideOffset = side;
            return panel;
        }

        /// <summary>Destroys a panel spawned by <see cref="SpawnPanel"/> (its whole grabbable root) and clears the reference.</summary>
        public static void DestroyPanel(ref MRButtonPanel panel)
        {
            if (panel == null)
                return;
            Object.Destroy(MRGrabbablePanel.RootOf(panel).gameObject);
            panel = null;
        }

        /// <summary>
        /// The headset camera, from the XROrigin: the MR rig tags nothing MainCamera, so
        /// <c>Camera.main</c> is null there.
        /// </summary>
        public static Camera ResolveCamera()
        {
            var origin = Object.FindAnyObjectByType<XROrigin>();
            if (origin != null && origin.Camera != null)
                return origin.Camera;
            return Camera.main;
        }
    }
}
