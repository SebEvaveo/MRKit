namespace Evaveo.MRKit.Platform.Pico
{
    /// <summary>
    /// Pincement d'une main, avec deux seuils : il se ferme tôt et ne s'ouvre que franchement (logique pure, testée).
    /// Deux sources, l'une suffit : le pincement du système et la distance pouce-index des articulations. Avant, il
    /// fallait serrer à 3,3-3,7 cm alors que des doigts collés se mesurent à 3 cm : un pincement sur quatre ou cinq
    /// passait (PICO, 2026-12-23).
    /// </summary>
    public sealed class PinchLatch
    {
        /// <summary>Distance pouce-index (m) : fermé en dessous de <c>Close</c>, ouvert au-dessus de <c>Release</c>, forcément ouvert à <c>Open</c>.</summary>
        public float Close = 0.042f, Release = 0.055f, Open = 0.065f;
        /// <summary>Valeur du système (0-1) : pince à partir de <c>SystemPress</c>, tient tant qu'elle dépasse <c>SystemRelease</c>.</summary>
        public float SystemPress = 0.6f, SystemRelease = 0.35f;
        /// <summary>Main perdue pendant un pincement (doigts masqués) : tenu encore ce temps (s).</summary>
        public float LostHold = 0.2f;

        float m_LastSeen = float.NegativeInfinity;

        public bool Pressed { get; private set; }

        /// <param name="distance">Distance pouce-index en mètres, négative si inconnue.</param>
        /// <param name="systemValue">Valeur de pincement du système, négative si inconnue.</param>
        /// <param name="systemPressed">Le système dit « pincé » (bouton).</param>
        public bool Update(float distance, float systemValue, bool systemPressed, float now)
        {
            m_LastSeen = now;
            var known = distance >= 0f;
            if (known && distance >= Open) return Pressed = false;   // doigts écartés : ouvert, quoi que dise le système
            var system = systemPressed || systemValue >= (Pressed ? SystemRelease : SystemPress);
            var joints = known && distance <= (Pressed ? Release : Close);
            return Pressed = system || joints;
        }

        /// <summary>Main perdue : vrai tant que le pincement en cours est encore tenu.</summary>
        public bool Lost(float now)
        {
            if (Pressed && now - m_LastSeen > LostHold) Pressed = false;
            return Pressed;
        }
    }
}
