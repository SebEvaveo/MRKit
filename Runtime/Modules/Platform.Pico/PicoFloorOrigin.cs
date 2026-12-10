using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

namespace Evaveo.MRKit.Platform.Pico
{
    /// <summary>
    /// Origine au sol sur PICO. Le scan de pièce PICO (tables, murs) est rendu par rapport au sol ; avec l'origine
    /// « Device » du rig (y = 0 aux yeux au démarrage), tout ce qui se pose sur la table scannée flottait ~1,5 m trop
    /// haut. Même bascule que la variante VR du Kit (<c>VrShell</c>), si le runtime sait faire le sol.
    /// </summary>
    public sealed class PicoFloorOrigin : MonoBehaviour
    {
        static readonly List<XRInputSubsystem> s_Inputs = new();

        void Start()
        {
            if (Application.isEditor) return;
            if (Evaveo.MRKit.Phone.PhoneMode.Active) { enabled = false; return; }   // téléphone : pas de casque PICO
            var supported = false;
            SubsystemManager.GetSubsystems(s_Inputs);
            foreach (var input in s_Inputs)
                if ((input.GetSupportedTrackingOriginModes() & TrackingOriginModeFlags.Floor) != 0)
                    supported = true;
            foreach (var origin in FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (supported) origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                Evaveo.MRKit.Core.MRKitLog.Info($"pico origin: {(supported ? "floor" : "floor not supported, kept " + origin.RequestedTrackingOriginMode)}");
            }
        }
    }
}
