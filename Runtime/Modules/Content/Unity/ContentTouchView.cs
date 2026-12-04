using System;
using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Objets de la maquette qu'on sélectionne directement (sans point) : une entité sans <c>poi</c> dont l'ancrage porte
    /// un <see cref="XRSimpleInteractable"/> (ex. la pyramide de Khéops). Sélection = <see cref="ContentRuntime.Select"/>
    /// (avec <c>selectToggles</c>, l'état bascule) ; survol = surbrillance d'un <see cref="BoxCutaway"/> de l'ancrage.
    /// </summary>
    public sealed class ContentTouchView : IDisposable
    {
        sealed class Hook
        {
            public XRSimpleInteractable Interactable;
            public UnityEngine.Events.UnityAction<SelectEnterEventArgs> Select;
            public UnityEngine.Events.UnityAction<HoverEnterEventArgs> Enter;
            public UnityEngine.Events.UnityAction<HoverExitEventArgs> Exit;
        }

        readonly List<Hook> m_Hooks = new List<Hook>();

        public ContentTouchView(ContentRuntime runtime)
        {
            foreach (var e in runtime.Document.AllEntities)
            {
                if (e.Has("poi")) continue;
                var anchor = runtime.Anchor(e.Id);
                if (anchor == null || !anchor.TryGetComponent<XRSimpleInteractable>(out var interactable)) continue;
                var cut = anchor.GetComponent<BoxCutaway>();
                var id = e.Id;
                var hook = new Hook
                {
                    Interactable = interactable,
                    Select = _ => runtime.Select(id),
                    Enter = _ => { if (cut != null && runtime.CanAct) cut.SetHighlight(true); },
                    Exit = _ => { if (cut != null) cut.SetHighlight(false); },
                };
                interactable.selectEntered.AddListener(hook.Select);
                interactable.hoverEntered.AddListener(hook.Enter);
                interactable.hoverExited.AddListener(hook.Exit);
                m_Hooks.Add(hook);
            }
        }

        public void Dispose()
        {
            foreach (var h in m_Hooks)
            {
                if (h.Interactable == null) continue;
                h.Interactable.selectEntered.RemoveListener(h.Select);
                h.Interactable.hoverEntered.RemoveListener(h.Enter);
                h.Interactable.hoverExited.RemoveListener(h.Exit);
            }
            m_Hooks.Clear();
        }
    }
}
