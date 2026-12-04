using System;
using Evaveo.MRKit.Core.Modules;
using UnityEngine;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Système Focus (spec §5) : applique <c>xp.focus</c> / <c>xp.zoom</c> au zoom de la maquette
    /// (<see cref="IBoardFocus"/>, ex. <c>BoardZoomPan</c> posé sur la maquette). Niveau 1 = l'échelle du composant
    /// <c>focus</c> de l'entité, chaque niveau en plus multiplie par le pas ; pas de focus = vue d'ensemble. La découpe de
    /// ce qui sort de la table est faite par le zoom de la maquette et ses shaders.
    /// </summary>
    public sealed class ContentFocusView : IDisposable
    {
        readonly ContentRuntime m_Runtime;
        readonly IBoardFocus m_Focus;
        readonly float m_Step;
        string m_Applied = "";

        public ContentFocusView(ContentRuntime runtime, IBoardFocus focus, float step)
        {
            m_Runtime = runtime;
            m_Focus = focus;
            m_Step = Mathf.Max(1.01f, step);
            m_Runtime.Changed += OnChanged;
            Apply();
        }

        public bool HasZoom => m_Focus != null;

        void OnChanged(string key, string value)
        {
            if (key == ContentKeys.Focus || key == ContentKeys.Zoom) Apply();
        }

        void Apply()
        {
            if (m_Focus == null) return;
            var state = m_Runtime.State;
            var entity = state.Get(ContentKeys.Focus) ?? "";
            var level = (int)ContentNumbers.Long(state.Get(ContentKeys.Zoom));
            var key = entity + "|" + level;
            if (key == m_Applied) return;
            m_Applied = key;
            var e = m_Runtime.Document.Find(entity);
            var spec = FocusSpec.Read(e);
            if (spec == null || level <= 0)
            {
                m_Focus.ResetFocus();
                return;
            }
            var anchor = m_Runtime.Anchor(entity);
            var target = anchor != null && !string.IsNullOrEmpty(spec.Point) ? anchor.Find(spec.Point) : null;
            m_Focus.Focus(target != null ? target : anchor, spec.Scale * Math.Pow(m_Step, level - 1));
        }

        public void Dispose() => m_Runtime.Changed -= OnChanged;
    }
}
