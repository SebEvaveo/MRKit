using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Table
{
    /// <summary>
    /// Scan de pièce d'un casque qui ne passe pas par AR Foundation (ex. PICO : Scene Capture en API native).
    /// Donne les mêmes formes plates que <c>PlateRoomScan</c> tire des boîtes et plans AR Foundation (Meta).
    /// Rien n'est gardé en pose monde : chaque lecture relit les ancres, comme pour les trackables.
    /// </summary>
    public interface IRoomSource
    {
        /// <summary>Vrai seulement sur le casque concerné (runtime OpenXR et extension présents).</summary>
        bool Available { get; }

        /// <summary>Autorisation Android sans laquelle le scan ne remonte rien.</summary>
        string ScenePermission { get; }

        /// <summary>Au moins une pièce du scan est localisée.</summary>
        bool IsRoomTracked { get; }

        /// <summary>Tables scannées (non filtrées par taille : <c>PlateRoomScan</c> s'en charge).</summary>
        void ReadTables(List<ScannedTable> tables);

        /// <summary>Tout meuble scanné (tables comprises).</summary>
        void ReadFurniture(List<ScannedTable> furniture);

        void ReadWalls(List<WallSegment> walls);

        /// <summary>
        /// Écart (m) vers l'autre hauteur possible des tables, quand le sol du scan et celui du casque ne sont pas au même
        /// niveau ; 0 si une seule est possible. La main posée sur la table tranche (<see cref="HandHeightProbe"/>).
        /// </summary>
        float AlternateHeight { get; }

        /// <summary>Lance le scan système du casque ; faux si impossible.</summary>
        bool RequestScan();

        /// <summary>Le scan a changé (pièces ajoutées ou retirées), levé sur le thread principal.</summary>
        event Action Changed;
    }

    /// <summary>Source de pièce du casque courant ; aucune = AR Foundation (Meta), le chemin historique.</summary>
    public static class RoomSources
    {
        static readonly List<IRoomSource> s_Sources = new();

        public static void Register(IRoomSource source)
        {
            if (source != null && !s_Sources.Contains(source))
                s_Sources.Add(source);
        }

        public static void Unregister(IRoomSource source) => s_Sources.Remove(source);

        /// <summary>La première source disponible sur ce casque, sinon null.</summary>
        public static IRoomSource Current
        {
            get
            {
                foreach (var s in s_Sources)
                    if (s.Available)
                        return s;
                return null;
            }
        }
    }
}
