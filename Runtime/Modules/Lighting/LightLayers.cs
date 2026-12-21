namespace Evaveo.MRKit.Lighting
{
    /// <summary>
    /// Calques de lumière du Kit (2026-12-18) : une plage de Rendering Layers aux noms génériques « Light Layer 01 » à
    /// « Light Layer 10 », partagée par toutes les XP. Une lumière isolée sur un calque n'éclaire que les objets de ce
    /// calque (ex. une lumière par planète, intensité réglée par planète). Une seule XP tourne à la fois : chacune peut
    /// réutiliser la plage ; ce qu'elle met sur chaque calque est noté dans sa fiche (module Lighting, tableau des usages).
    /// Les bits sont fixes (2 à 11) : ce sont eux qui sont enregistrés sur les objets, les noms ne servent qu'à l'Editor.
    /// </summary>
    public static class LightLayers
    {
        /// <summary>Nombre de calques de la plage.</summary>
        public const int Count = 10;

        /// <summary>Indice de Rendering Layer du calque 01 (0 = Default, 1 = réservé au projet).</summary>
        public const int FirstIndex = 2;

        /// <summary>Nom du calque <paramref name="slot"/> (1 à <see cref="Count"/>).</summary>
        public static string Name(int slot) => $"Light Layer {slot:00}";

        /// <summary>Indice de Rendering Layer du calque <paramref name="slot"/> (1 à <see cref="Count"/>).</summary>
        public static int Index(int slot) => FirstIndex + slot - 1;

        /// <summary>Masque de Rendering Layers du calque <paramref name="slot"/> (1 à <see cref="Count"/>).</summary>
        public static uint Mask(int slot) => 1u << Index(slot);

        public static bool IsValid(int slot) => slot >= 1 && slot <= Count;
    }
}
