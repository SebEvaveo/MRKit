using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Objets de la maquette qu'on sélectionne directement (sans point) : une entité sans <c>poi</c> dont l'ancrage porte
    /// un <see cref="XRSimpleInteractable"/> (ex. la pyramide de Khéops). Sélection = <see cref="ContentRuntime.Select"/>
    /// (avec <c>selectToggles</c>, l'état bascule) ; survol = surbrillance d'un <see cref="BoxCutaway"/> de l'ancrage.
    /// Un objet invisible ne se touche pas : ses colliders sont coupés, sinon il bloque ce qui est derrière lui (les
    /// quatre cartes d'indice du système solaire, pas encore posées, cachaient les planètes ; 2026-12-23).
    /// </summary>
    public sealed class ContentTouchView : IDisposable
    {
        sealed class Hook
        {
            public XRSimpleInteractable Interactable;
            public string Entity;
            public bool OnlyWhenUsed;
            public Renderer[] Renderers;
            // Colliders actifs dans la maquette : ceux que l'artiste a coupés le restent.
            public Collider[] Colliders;
            public UnityEngine.Events.UnityAction<SelectEnterEventArgs> Select;
            public UnityEngine.Events.UnityAction<HoverEnterEventArgs> Enter;
            public UnityEngine.Events.UnityAction<HoverExitEventArgs> Exit;
        }

        readonly List<Hook> m_Hooks = new List<Hook>();
        readonly ContentRuntime m_Runtime;

        public ContentTouchView(ContentRuntime runtime)
        {
            m_Runtime = runtime;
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
                    Entity = id,
                    OnlyWhenUsed = TouchSpec.Read(e).OnlyWhenUsed,
                    Renderers = anchor.GetComponentsInChildren<Renderer>(true),
                    Colliders = Array.FindAll(interactable.colliders.Count > 0
                        ? interactable.colliders.ToArray() : anchor.GetComponentsInChildren<Collider>(true), c => c != null && c.enabled),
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

        /// <summary>À chaque image : seuls les objets visibles (et utiles, <c>touch.when = used</c>) arrêtent le rayon et le doigt.</summary>
        public void Tick()
        {
            foreach (var h in m_Hooks)
            {
                if (h.Interactable == null) continue;
                var on = Visible(h.Renderers) && (!h.OnlyWhenUsed || m_Runtime.Answers(h.Entity));
                foreach (var c in h.Colliders)
                    if (c != null && c.enabled != on) c.enabled = on;
            }
        }

        static bool Visible(Renderer[] renderers)
        {
            if (renderers.Length == 0) return true;   // zone de touche sans dessin : voulue ainsi
            foreach (var r in renderers)
                if (r != null && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy) return true;
            return false;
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
