using System;
using UnityEngine;

namespace Evaveo.MRKit.Colocation
{
    /// <summary>Réglages du module Colocation (repris des champs « Shared board » de <c>XpBootstrap</c>).</summary>
    [Serializable]
    public sealed class ColocationSettings
    {
        [Tooltip("Shared board: how far, in metres, the host's own table may be from its head.")]
        [Min(0.1f)] public float TableReach = 4f;

        [Tooltip("Shared board: seconds between two readings of the scan while the board is not placed yet (participant " +
                 "looking for the host's table). Once placed, the scan is not read again until a wake, a recentre or a " +
                 "new scan.")]
        [Min(0.02f)] public float RescanInterval = 0.4f;

        [Tooltip("Shared board: height of the board above the table top, in metres.")]
        public float BoardHeight = 0.005f;

        [Tooltip("Shared board: metres from a table corner within which a pinch takes that corner (heading given by " +
                 "pinching two corners of the presenter's edge).")]
        [Min(0.01f)] public float CornerSnap = 0.3f;

        [Tooltip("Shared board: target set on each corner of the table to give its heading (a prefab with a PoiPoint, " +
                 "e.g. Kit/Poi/Prefabs/PF_PoiPoint). Empty: pinch at the corners on the bare table.")]
        public GameObject CornerTarget;

        [Tooltip("Shared board: scale of the corner targets.")]
        [Min(0.01f)] public float CornerTargetScale = 1f;

        [Tooltip("Shared board: colour of the corner targets (the XP's primary colour).")]
        public Color CornerColor = Color.white;

        [Tooltip("Wake or recentre: seconds to let the runtime put the scanned room back before the board is placed " +
                 "again on its table (hidden meanwhile).")]
        [Min(0f)] public float RecheckDelay = 1f;

        [Tooltip("Wake or recentre: seconds after the board is placed again during which it keeps following its table " +
                 "box, while Quest finishes putting the room back (the box can still turn).")]
        [Min(0f)] public float FollowAfterWake = 10f;
    }
}
