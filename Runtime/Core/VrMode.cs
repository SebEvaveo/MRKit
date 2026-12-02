using UnityEngine;

namespace Evaveo.MRKit.VR
{
    /// <summary>
    /// Full-VR variant of an XP (build « VR » of the Gestionnaire): no passthrough, no room scan. A virtual room is
    /// spawned and the board sits on its <see cref="VrTable"/>. Turned on by the Kit's <c>VRShell</c> scene, which is
    /// only in the VR build (the MR build never has it): the choice is made at build time, never in the app.
    /// </summary>
    public static class VrMode
    {
        /// <summary>Set by the VR shell in its Awake (before the XP's scene is loaded).</summary>
        public static bool Forced;

        public static bool Active => Forced;

        /// <summary>The Kit's room, set by the VR shell; used when the XP's sheet has none.</summary>
        public static GameObject DefaultRoom;

        /// <summary>The XP's own room if it has one, else the Kit's (null if neither).</summary>
        public static GameObject ResolveRoom(GameObject xpRoom, GameObject kitRoom) => xpRoom != null ? xpRoom : kitRoom;
    }
}
