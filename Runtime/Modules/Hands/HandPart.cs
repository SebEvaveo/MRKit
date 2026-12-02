using UnityEngine;
using UnityEngine.XR.Hands;

namespace Evaveo.MRKit.Hands
{
    /// <summary>Tag on each collider of a physics hand: which hand, which part, and that hand's palm.</summary>
    public sealed class HandPart : MonoBehaviour
    {
        public Handedness Hand;
        public HandPartKind Kind;
        public Transform Palm;
    }
}
