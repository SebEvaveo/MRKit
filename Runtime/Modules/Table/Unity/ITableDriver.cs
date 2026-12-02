namespace Evaveo.MRKit.Table
{
    /// <summary>État partagé entre les étapes « permissions » et « table » du module Placement.Table.</summary>
    public sealed class TableStartup
    {
        /// <summary>Autorisation de lire la pièce scannée accordée (sinon : plateau devant le joueur).</summary>
        public bool SceneGranted;
    }

    /// <summary>
    /// Ce que l'étape « table » demande au monde : savoir si le plateau est sur une table scannée, relancer le scan,
    /// poser le plateau devant le joueur (avec ou sans table de repli) ou sur la table de la pièce virtuelle (VR).
    /// </summary>
    public interface ITableDriver
    {
        bool OnTable { get; }

        bool HasVrTable { get; }

        void RequestScan();

        void PlaceInFront(bool fallbackTable);

        void PlaceOnVrTable();
    }
}
