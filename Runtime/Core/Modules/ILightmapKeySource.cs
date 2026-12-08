using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.Core.Modules
{
    /// <summary>
    /// Ce qui choisit la lumière cuite d'un prefab (Kit Lighting, <c>LightmapVariantDriver</c>) : une clé courante (ex. l'id
    /// d'une époque, d'une saison, d'un état de chantier) et son changement. Implémentée par n'importe quel module (ex.
    /// <c>CarteBoard</c> de Plateau3D : la clé est l'époque) sans dépendre du module Lighting.
    /// </summary>
    public interface ILightmapKeySource
    {
        /// <summary>Clé courante (null ou vide : aucune).</summary>
        string LightmapKey { get; }

        /// <summary>
        /// Ordre des clés, pour les replis « la variante cuite précédente / suivante » quand la clé courante n'a pas de
        /// cuisson. Null : pas d'ordre.
        /// </summary>
        IReadOnlyList<string> LightmapKeyOrder { get; }

        event Action<string> LightmapKeyChanged;
    }

    /// <summary>
    /// Source qui sait montrer un état sur-le-champ, dans l'Editor (Kit Lighting : cuisson d'une variante par clé de
    /// <see cref="ILightmapKeySource.LightmapKeyOrder"/>, dans l'ordre). Ex. <c>CarteBoard</c> : montre l'époque.
    /// </summary>
    public interface ILightmapKeyPreview : ILightmapKeySource
    {
        void ShowLightmapKey(string key);
    }

    /// <summary>
    /// Lumière cuite qu'un outil Editor peut montrer hors Play puis remettre (Kit Lighting : <c>LightmapVariantDriver</c>).
    /// Ex. l'aperçu des époques de Plateau3D, sans dépendre du module Lighting.
    /// </summary>
    public interface ILightmapPreview
    {
        /// <summary>Montre la cuisson de la clé (ou son repli) ; relève d'abord l'état de la scène. Faux : rien à montrer.</summary>
        bool ShowLightmapPreview(string key);

        /// <summary>Remet la scène exactement comme avant le premier <see cref="ShowLightmapPreview"/>.</summary>
        void EndLightmapPreview();
    }
}
