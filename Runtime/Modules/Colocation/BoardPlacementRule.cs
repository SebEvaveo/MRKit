namespace Evaveo.MRKit.Colocation
{
    /// <summary>Qui tient le plateau : le placement local de <c>TablePlacement</c> ou le placement partagé.</summary>
    public enum BoardPlacement
    {
        Local,
        Shared,
    }

    /// <summary>Placement choisi, et si le plateau doit être visible.</summary>
    public readonly struct BoardPlacementChoice
    {
        public BoardPlacementChoice(BoardPlacement placement, bool visible)
        {
            Placement = placement;
            Visible = visible;
        }

        public BoardPlacement Placement { get; }

        public bool Visible { get; }
    }

    /// <summary>
    /// Règle du plateau d'un casque colocalisé. Table de l'hôte retrouvée (ou hôte posé) : placement partagé, montré.
    /// Hôte pas encore posé : placement local. Participant non résolu : placement partagé caché (jamais deviné), sauf
    /// parti seul (« Continuer seul ») : placement local montré, non aligné.
    /// </summary>
    public static class BoardPlacementRule
    {
        public static BoardPlacementChoice Decide(bool host, bool unaligned, bool sharedResolved)
        {
            if (sharedResolved)
                return new BoardPlacementChoice(BoardPlacement.Shared, true);
            if (host || unaligned)
                return new BoardPlacementChoice(BoardPlacement.Local, true);
            return new BoardPlacementChoice(BoardPlacement.Shared, false);
        }
    }
}
