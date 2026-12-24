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
        IBoardFocus m_Focus;
        readonly float m_Step;
        readonly Transform m_Board;
        string m_Applied = "";

        /// <param name="board">Racine de la maquette : les chemins <c>shape</c> / <c>extend</c> qui ne sont pas sous l'ancre de
        /// l'entité y sont cherchés.</param>
        public ContentFocusView(ContentRuntime runtime, IBoardFocus focus, float step, Transform board = null)
        {
            m_Board = board;
            m_Runtime = runtime;
            m_Focus = focus;
            m_Step = Mathf.Max(1.01f, step);
            m_Runtime.Changed += OnChanged;
            Apply();
        }

        public bool HasZoom => m_Focus != null;

        /// <summary>Zoom fourni plus tard par un autre module (service <see cref="IBoardFocus"/>, la visite Plateau 3D) quand la
        /// maquette n'en porte pas : l'état en cours est appliqué tout de suite.</summary>
        public void Bind(IBoardFocus focus)
        {
            if (m_Focus != null || focus == null) return;
            m_Focus = focus;
            m_Applied = "|0";   // rien de demandé pour l'instant : ne pas remettre à plat un zoom de la visite
            Apply();
        }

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
            var shapeAt = Under(anchor, spec.Shape);
            var shape = shapeAt != null ? shapeAt.GetComponent<Renderer>() : null;
            var extensions = new System.Collections.Generic.List<BoxCollider>();
            foreach (var path in spec.Extend)
            {
                var t = Under(anchor, path);
                var box = t != null ? t.GetComponent<BoxCollider>() : null;
                if (box != null) extensions.Add(box);
            }
            // Avec une forme, la maquette cadre la zone : le niveau ne fait que multiplier ce cadrage.
            var zoom = (shape != null ? 1 : spec.Scale) * Math.Pow(m_Step, level - 1);
            m_Focus.Focus(target != null ? target : anchor, zoom, shape, extensions);
        }

        /// <summary>Chemin sous l'ancre de l'entité, sinon sous la maquette.</summary>
        Transform Under(Transform anchor, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var t = anchor != null ? anchor.Find(path) : null;
            return t != null ? t : m_Board != null ? m_Board.Find(path) : null;
        }

        public void Dispose() => m_Runtime.Changed -= OnChanged;
    }
}
