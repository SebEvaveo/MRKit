using System;
using UnityEngine;

namespace Evaveo.MRKit.Table
{
    /// <summary>Réglages du module Placement.Table (repris de la fiche d'XP et des champs table de <c>XpBootstrap</c>).</summary>
    [Serializable]
    public sealed class TableSettings
    {
        [Tooltip("Board prefab, placed on the scanned table (else in front of the player).")]
        public GameObject Board;

        [Tooltip("Mixed reality, « Table virtuelle » chosen: table put under the board so it does not float. Empty: none.")]
        public GameObject FallbackTable;

        [Tooltip("Height of the fallback table's top, in metres: the table goes that far below the board's origin.")]
        [Min(0f)] public float FallbackTableHeight = 0.75f;

        [Tooltip("Full VR: the XP's room, spawned at the world origin. Empty: the Kit's room (VRShell).")]
        public GameObject VrRoom;

        [Tooltip("Seconds to wait for a scanned table before offering a rescan / front placement.")]
        [Min(0.1f)] public float SearchSeconds = 6f;
    }
}
