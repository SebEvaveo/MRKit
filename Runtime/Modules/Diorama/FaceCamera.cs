using UnityEngine;

namespace Evaveo.MRKit.Diorama
{
    /// <summary>
    /// tourne cet objet face à la caméra (Editor et Play) : halos des phares, portés par les véhicules.
    /// </summary>
    [ExecuteAlways]
    public class FaceCamera : MonoBehaviour
    {
        [Tooltip("Vide = Camera.main.")] public Camera viewCamera;

        void LateUpdate()
        {
            var cam = ViewPointer.Resolve(viewCamera);
            if (cam) transform.rotation = ViewPointer.Facing(transform.position, cam);
        }
    }
}
