using UnityEngine;
using Unity.XR.OpenXR.Features.PICOSupport;

namespace Evaveo.MRKit.Platform.Pico
{
    /// <summary>
    /// Passthrough PICO : le runtime PICO ne montre la pièce que si l'app le demande (couche plein écran de
    /// <see cref="PassthroughFeature"/>) ; le Quest l'ouvre seul par la session AR. Allumé au démarrage et à chaque
    /// retour au premier plan, jamais en VR complète (<see cref="Evaveo.MRKit.VR.VrMode"/>).
    /// </summary>
    public sealed class PicoPassthrough : MonoBehaviour
    {
        void Start() => Apply();

        // Back from the PICO menu or sleep: the full-screen layer is asked for again.
        void OnApplicationPause(bool paused)
        {
            if (!paused) Apply();
        }

        static void Apply()
        {
            if (Application.isEditor || Evaveo.MRKit.VR.VrMode.Active) return;
            if (PassthroughFeature.EnableVideoSeeThrough) PassthroughFeature.EnableSeeThroughManual(true);
            else PassthroughFeature.EnableVideoSeeThrough = true;
        }
    }
}
