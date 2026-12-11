using Evaveo.MRKit.Editor.Package;
using UnityEditor;

namespace Evaveo.MRKit.Plateau3D.Editor
{
    /// <summary>
    /// Les époques d'un <see cref="CarteBoard"/> pour la cuisson par clé du module Lighting (2026-12-10) : passe par
    /// <see cref="EpochPreview"/>, qui relève la scène avant de montrer une époque et la remet ensuite.
    /// </summary>
    [InitializeOnLoad]
    sealed class EpochLightmapPreview : ILightmapKeyEditorPreview
    {
        static EpochLightmapPreview() => LightmapKeyEditorPreview.Register(new EpochLightmapPreview());

        public bool Handles(UnityEngine.Object source) => source is CarteBoard;

        public bool Show(UnityEngine.Object source, string key)
        {
            if (source is not CarteBoard board) return false;
            EpochPreview.Show(board, key, false);
            return EpochPreview.Current == key;
        }

        public void Restore() => EpochPreview.Restore();
    }
}
