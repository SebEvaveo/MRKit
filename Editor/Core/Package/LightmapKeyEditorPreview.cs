using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Editor.Package
{
    /// <summary>
    /// Aperçu Editor d'un état de lumière cuite (2026-12-10) : montre la clé d'une source
    /// (<see cref="Evaveo.MRKit.Core.Modules.ILightmapKeySource"/>, ex. l'époque d'un <c>CarteBoard</c>) dans la scène,
    /// hors Play et sans ses lightmaps, puis remet la scène exactement comme avant. Le module qui possède la source
    /// l'enregistre (<see cref="LightmapKeyEditorPreview.Register"/>) ; le module Lighting s'en sert pour cuire une
    /// variante par clé dans la scène ouverte, sans dépendre de ce module.
    /// </summary>
    public interface ILightmapKeyEditorPreview
    {
        /// <summary>Vrai si cet aperçu sait montrer les clés de <paramref name="source"/>.</summary>
        bool Handles(Object source);

        /// <summary>Montre <paramref name="key"/> sans lightmaps (la cuisson part de la scène telle quelle). Faux : impossible.</summary>
        bool Show(Object source, string key);

        /// <summary>Remet la scène comme avant le premier <see cref="Show"/>.</summary>
        void Restore();
    }

    /// <summary>Registre des aperçus Editor de clés de lumière cuite (<see cref="ILightmapKeyEditorPreview"/>).</summary>
    public static class LightmapKeyEditorPreview
    {
        static readonly List<ILightmapKeyEditorPreview> s_All = new();

        public static void Register(ILightmapKeyEditorPreview preview)
        {
            if (preview != null && !s_All.Contains(preview)) s_All.Add(preview);
        }

        /// <summary>L'aperçu qui sait montrer <paramref name="source"/>, sinon null.</summary>
        public static ILightmapKeyEditorPreview For(Object source)
        {
            if (source == null) return null;
            foreach (var p in s_All)
                if (p.Handles(source)) return p;
            return null;
        }
    }
}
