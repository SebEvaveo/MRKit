using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Poi;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Evaveo.MRKit.Content
{
    /// <summary>
    /// Système Poi (spec §5) : un point par entité qui a le composant <c>poi</c>. Le point déjà posé dans la maquette
    /// sous l'ancrage est repris tel quel ; sinon le prefab de point du Kit est posé à l'ancrage. Étiquette = texte de
    /// la clé, couleur = couleur principale de la fiche ; toucher le point = <see cref="ContentRuntime.Select"/>.
    /// La visibilité suit l'état (<see cref="PoiVisibility"/>). Ne décide rien d'autre.
    /// </summary>
    public sealed class ContentPoiView : IDisposable
    {
        sealed class Item
        {
            public ContentEntity Entity;
            public PoiSpec Spec;
            public PoiPoint Point;
            public bool Spawned;
            public Action<PoiPoint> OnActivated;
        }

        readonly ContentRuntime m_Runtime;
        readonly Func<string> m_Role;
        readonly ContentTexts m_Texts;
        readonly List<Item> m_Items = new List<Item>();
        // Parcours en pointillés (PoiPath de la maquette) entre les points de la visite, dans l'ordre des pas.
        PoiPath m_Path;
        readonly List<Transform> m_PathPoints = new List<Transform>();
        readonly List<Item> m_PathItems = new List<Item>();
        readonly List<bool> m_PathVisible = new List<bool>();

        public ContentPoiView(ContentRuntime runtime, GameObject pointPrefab, Color color, ContentTexts texts, Func<string> role,
            List<string> problems)
        {
            m_Runtime = runtime;
            m_Role = role;
            m_Texts = texts;
            foreach (var e in runtime.Document.AllEntities)
            {
                var spec = PoiSpec.Read(e);
                if (spec == null) continue;
                var anchor = runtime.Anchor(e.Id);
                if (anchor == null) continue;   // ancrage absent : déjà signalé
                // Repère d'ancrage laissé inactif dans la maquette (ancien code qui l'allumait) : le point vit dessous, la vue décide.
                if (!anchor.gameObject.activeSelf) anchor.gameObject.SetActive(true);
                var item = new Item { Entity = e, Spec = spec, Point = FindAuthored(anchor, runtime) };
                if (item.Point == null)
                {
                    if (pointPrefab == null)
                    {
                        problems.Add($"{e.Id} : pas de point dans la maquette et pas de prefab de point.");
                        continue;
                    }
                    var go = Object.Instantiate(pointPrefab, anchor, false);
                    go.name = "Point " + e.Id;
                    go.transform.localPosition = new Vector3(spec.Offset[0], spec.Offset[1], spec.Offset[2]);
                    item.Point = go.GetComponentInChildren<PoiPoint>(true);
                    item.Spawned = true;
                    if (item.Point == null)
                    {
                        problems.Add($"{e.Id} : le prefab de point n'a pas de PoiPoint.");
                        Object.Destroy(go);
                        continue;
                    }
                }
                item.Point.SetColor(color);
                var id = e.Id;
                item.OnActivated = _ => m_Runtime.Select(id);
                item.Point.Activated += item.OnActivated;
                m_Items.Add(item);
            }
            foreach (var step in runtime.Document.Scenario.Steps)
            {
                var item = m_Items.Find(i => i.Entity.Id == step.Entity);
                if (item == null) continue;
                m_PathItems.Add(item);
                m_PathPoints.Add(item.Point.Anchor);
            }
            if (m_PathItems.Count > 1 && m_Items.Count > 0)
            {
                var root = m_Items[0].Point.transform.root;
                m_Path = root.GetComponentInChildren<PoiPath>(true);
                if (m_Path != null) m_Path.SetColor(color);
            }
            Relabel();
            Refresh();
            m_Runtime.Changed += OnChanged;
            TextSources.Changed += Relabel;
        }

        /// <summary>Le point de cette entité (pour y accrocher une fiche), null sans point.</summary>
        public PoiPoint PointOf(string entity)
        {
            foreach (var i in m_Items)
                if (i.Entity.Id == entity) return i.Point;
            return null;
        }

        /// <summary>Recalcule la visibilité de tous les points (changement d'état, de rôle).</summary>
        public void Refresh()
        {
            var canAct = m_Runtime.CanAct;
            var role = m_Role();
            foreach (var i in m_Items)
            {
                if (i.Point == null) continue;
                var visible = PoiVisibility.IsVisible(m_Runtime.Document, i.Entity, i.Spec, m_Runtime.State, canAct, role);
                if (i.Point.gameObject.activeSelf != visible) i.Point.gameObject.SetActive(visible);
            }
            if (m_Path != null)
            {
                m_PathVisible.Clear();
                foreach (var i in m_PathItems) m_PathVisible.Add(i.Point != null && i.Point.gameObject.activeInHierarchy);
                m_Path.Show(m_PathPoints, m_PathVisible);
            }
        }

        void OnChanged(string key, string value) => Refresh();

        void Relabel()
        {
            if (m_Items.Exists(i => i.Point == null))
            {
                Dispose();   // maquette détruite (sortie du Play)
                return;
            }
            foreach (var i in m_Items)
                if (!string.IsNullOrEmpty(i.Spec.Label)) i.Point.SetLabel(m_Texts.Get(i.Spec.Label));
        }

        /// <summary>Le point posé dans la maquette sous l'ancrage, sans descendre dans l'ancrage d'une autre entité.</summary>
        static PoiPoint FindAuthored(Transform anchor, ContentRuntime runtime)
        {
            if (anchor.TryGetComponent<PoiPoint>(out var own)) return own;
            foreach (Transform child in anchor)
            {
                if (runtime.IsAnchor(child)) continue;
                var found = child.GetComponentInChildren<PoiPoint>(true);
                if (found != null && !runtime.IsAnchorBetween(found.transform, anchor)) return found;
            }
            return null;
        }

        /// <summary>Effet « attirer l'œil » sur le point de l'entité (s'il en a un).</summary>
        public void SetAttention(string entity, bool on)
        {
            foreach (var item in m_Items)
                if (item.Entity.Id == entity && item.Point != null) item.Point.Attention = on;
        }

        public void Dispose()
        {
            if (m_Path != null) m_Path.Hide();
            m_Runtime.Changed -= OnChanged;
            TextSources.Changed -= Relabel;
            foreach (var i in m_Items)
            {
                if (i.Point == null) continue;
                i.Point.Activated -= i.OnActivated;
                if (i.Spawned) Object.Destroy(i.Point.gameObject);
            }
            m_Items.Clear();
        }
    }

    /// <summary>Textes du contenu : clé → texte dans la langue courante (table du contenu), la clé si absente.</summary>
    public sealed class ContentTexts
    {
        readonly string m_Table;

        public ContentTexts(string table) => m_Table = table;

        public string Table => m_Table;

        public string Get(string key, string fallback = null)
        {
            if (string.IsNullOrEmpty(key)) return "";
            return TextSources.Current.Get(m_Table, key, fallback ?? key);
        }
    }
}
