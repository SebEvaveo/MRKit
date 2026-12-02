using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Themed catalogue panel (<c>MRCatalogPanel.uxml</c>, styled by <c>Theme.uss</c> only): tabs, a page of tiles
    /// (name + optional picture) that the user drags out onto the scene, and an optional row of tools (one active).
    /// The XP fills it from data (<see cref="SetTabs"/>, <see cref="SetTiles"/>, <see cref="SetTools"/>) and listens to
    /// <see cref="TabChanged"/>, <see cref="ToolSelected"/>, <see cref="TileDragged"/> and <see cref="TileDropped"/>;
    /// it never builds UI. Drag works with both inputs:
    ///  - ray (far NearFar, or a near pinch): press on a tile, aim at the scene, release: dropped along the ray at release;
    ///  - finger (poke): touch a tile, carry the finger over the scene and hold it still: dropped under the finger.
    /// Rays come from <see cref="MRInteractorRay"/> (stable aim, never the cone-cast end point). Never follows the head.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MRCatalogPanel : MonoBehaviour
    {
        [SerializeField]
        string m_Title = "Catalogue";

        [SerializeField, Min(1), Tooltip("Tiles per page (4 columns fit the default layout: 8 = two rows).")]
        int m_TilesPerPage = 8;

        [SerializeField, TextArea(1, 3), Tooltip("Help line shown under the tiles.")]
        string m_Help = "Tirez une vignette sur la scène (rayon : visez puis relâchez ; doigt : posez-le et attendez).";

        [Header("Finger drop")]
        [SerializeField, Range(0.01f, 0.3f), Tooltip("The finger must go this far from the panel (metres) before a drop can happen.")]
        float m_PokeMinAway = 0.06f;

        [SerializeField, Range(0.001f, 0.02f), Tooltip("Movement per frame (metres) under which the finger counts as still.")]
        float m_PokeStill = 0.004f;

        [SerializeField, Range(0.1f, 2f), Tooltip("Seconds the finger must stay still over the scene to drop the tile.")]
        float m_PokeDwell = 0.45f;

        [SerializeField, Range(1f, 20f), Tooltip("A carried tile is abandoned after this many seconds.")]
        float m_PokeTimeout = 8f;

        [SerializeField, Tooltip("Direction of a finger touch (world): the drop ray goes down from the fingertip.")]
        Vector3 m_TouchDown = Vector3.down;

        public MRCatalogPanelModel Model { get; } = new();

        /// <summary>Raised every frame of a drag with the tile and the current world ray (preview).</summary>
        public event Action<MRCatalogPanelModel.Tile, Ray> TileDragged;

        /// <summary>Raised once with the tile and the world ray at release: the XP places the object there.</summary>
        public event Action<MRCatalogPanelModel.Tile, Ray> TileDropped;

        /// <summary>A drag was abandoned (tab changed, panel disabled, timeout).</summary>
        public event Action DragCancelled;

        public event Action<int> TabChanged
        {
            add => Model.TabChanged += value;
            remove => Model.TabChanged -= value;
        }

        public event Action<int> ToolSelected
        {
            add => Model.ToolSelected += value;
            remove => Model.ToolSelected -= value;
        }

        UIDocument m_Document;
        XRSimpleInteractable m_Interactable;
        bool m_Dirty = true;
        IXRInteractor m_DragInteractor;
        bool m_DragFar;
        Vector3 m_CarryFrom;
        Vector3 m_LastTip;
        float m_CarryUntil;
        string m_Status = "";
        int m_DraggedSlotShown = -1;

        VisualElement Root => m_Document != null ? m_Document.rootVisualElement : null;

        void Awake()
        {
            m_Document = GetComponent<UIDocument>();
            m_Interactable = GetComponent<XRSimpleInteractable>();
            Model.Title = m_Title;
            Model.TilesPerPage = m_TilesPerPage;
            Model.StructureChanged += () => m_Dirty = true;
        }

        void OnEnable()
        {
            m_Dirty = true;
            var root = Root;
            if (root != null)
            {
                root.Q<Button>("page-previous").clicked += OnPrevious;
                root.Q<Button>("page-next").clicked += OnNext;
            }
            if (m_Interactable != null)
            {
                m_Interactable.selectEntered.AddListener(OnSelectEntered);
                m_Interactable.selectExited.AddListener(OnSelectExited);
            }
        }

        void OnDisable()
        {
            var root = Root;
            if (root != null)
            {
                root.Q<Button>("page-previous").clicked -= OnPrevious;
                root.Q<Button>("page-next").clicked -= OnNext;
            }
            if (m_Interactable != null)
            {
                m_Interactable.selectEntered.RemoveListener(OnSelectEntered);
                m_Interactable.selectExited.RemoveListener(OnSelectExited);
            }
            Cancel();
        }

        void OnPrevious() => Model.PreviousPage();
        void OnNext() => Model.NextPage();

        // ------------------------------------------------------------------------------------ data

        public void SetTitle(string title)
        {
            m_Title = title;
            Model.Title = title;
            m_Dirty = true;
        }

        public void SetStatus(string status)
        {
            m_Status = status ?? "";
            var label = Root?.Q<Label>("status");
            if (label == null) return;
            label.text = m_Status;
            label.style.display = string.IsNullOrEmpty(m_Status) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void SetHelp(string help)
        {
            m_Help = help ?? "";
            var label = Root?.Q<Label>("help");
            if (label == null) return;
            label.text = m_Help;
            label.style.display = string.IsNullOrEmpty(m_Help) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void SetTabs(IList<string> labels) => Model.SetTabs(labels);

        public void SetTiles(int tab, IEnumerable<MRCatalogPanelModel.Tile> tiles) => Model.SetTiles(tab, tiles);

        /// <summary>Tool row; an empty list hides it.</summary>
        public void SetTools(IList<string> labels, int active = -1) => Model.SetTools(labels, active);

        public void SelectTab(int tab, bool notify = true) => Model.SelectTab(tab, notify);

        public void SelectTool(int tool, bool notify = true) => Model.SelectTool(tool, notify);

        // ------------------------------------------------------------------------------------ drawing

        void Update()
        {
            if (m_Dirty) Rebuild();
            Drag();
        }

        void Rebuild()
        {
            var root = Root;
            if (root == null) return;
            m_Dirty = false;
            m_DraggedSlotShown = -1;
            root.Q<Label>("title").text = Model.Title;
            SetStatus(m_Status);
            SetHelp(m_Help);

            var tabs = root.Q<VisualElement>("tabs");
            tabs.Clear();
            for (var i = 0; i < Model.Tabs.Count; i++)
            {
                var index = i;
                var tab = new Button(() => Model.SelectTab(index)) { text = Model.Tabs[i] };
                tab.AddToClassList("mr-tab");
                tab.EnableInClassList("mr-tab--active", i == Model.ActiveTab);
                tabs.Add(tab);
            }
            tabs.style.display = Model.Tabs.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;

            var tiles = root.Q<VisualElement>("tiles");
            tiles.Clear();
            for (var slot = 0; slot < Model.SlotsOnPage; slot++)
            {
                var data = Model.TabTiles[Model.TileAt(slot)];
                var tile = new VisualElement { name = "tile-" + slot, userData = slot };
                tile.AddToClassList("mr-tile");
                // Unity "fake null": an unassigned Sprite field is a non-null C# object that compares equal to null.
                if (data.Icon is UnityEngine.Object picture && picture != null)
                {
                    var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("mr-tile-icon");
                    if (data.Icon is Sprite sprite) icon.style.backgroundImage = new StyleBackground(sprite);
                    else if (data.Icon is Texture2D texture) icon.style.backgroundImage = new StyleBackground(texture);
                    tile.Add(icon);
                }
                var label = new Label(data.Label) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("mr-tile-label");
                tile.Add(label);
                tiles.Add(tile);
            }

            var pager = root.Q<VisualElement>("pager");
            pager.style.display = Model.PageCount > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q<Label>("page").text = $"{Model.Page + 1} / {Model.PageCount}";
            root.Q<Button>("page-previous").SetEnabled(Model.Page > 0);
            root.Q<Button>("page-next").SetEnabled(Model.Page < Model.PageCount - 1);

            var tools = root.Q<VisualElement>("tools");
            tools.Clear();
            for (var i = 0; i < Model.Tools.Count; i++)
            {
                var index = i;
                var tool = new Button(() => Model.SelectTool(index)) { text = Model.Tools[i] };
                tool.AddToClassList("mr-tool");
                tool.EnableInClassList("mr-tool--active", i == Model.ActiveTool);
                tools.Add(tool);
            }
            tools.style.display = Model.Tools.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void ShowDragged()
        {
            var slot = Model.IsDragging ? Model.DraggedTile - Model.Page * Model.TilesPerPage : -1;
            if (slot == m_DraggedSlotShown) return;
            var tiles = Root?.Q<VisualElement>("tiles");
            if (tiles == null) return;
            for (var i = 0; i < tiles.childCount; i++)
                tiles[i].EnableInClassList("mr-tile--dragging", i == slot);
            m_DraggedSlotShown = slot;
        }

        // ------------------------------------------------------------------------------------ drag

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (Model.IsDragging || m_Document.runtimePanel == null) return;
            var interactor = args.interactorObject;
            var poke = interactor is XRPokeInteractor;
            Vector3 point;
            if (poke)
                point = interactor.GetAttachTransform(m_Interactable).position;
            else
            {
                // Ray: where the aimed ray crosses the document's plane.
                if (!MRInteractorRay.TryGet(interactor, m_Interactable, m_TouchDown, out var ray)) return;
                var plane = new Plane(transform.forward, transform.position);
                if (!MRInteractorRay.IsFar(interactor))
                    point = interactor.GetAttachTransform(m_Interactable).position;
                else if (plane.Raycast(ray, out var enter)) point = ray.GetPoint(enter);
                else return;
            }
            var slot = SlotAt(point);
            if (slot < 0 || !Model.BeginDrag(slot)) return;
            m_DragInteractor = interactor;
            m_DragFar = !poke && MRInteractorRay.IsFar(interactor);
            ShowDragged();
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            if (!Model.IsDragging || args.interactorObject != m_DragInteractor || Model.IsCarried) return;
            if (args.isCanceled) { Cancel(); return; }
            if (m_DragInteractor is XRPokeInteractor)
            {
                // The finger left the panel holding the tile: carry it until it rests over the scene.
                m_CarryFrom = m_LastTip = m_DragInteractor.GetAttachTransform(m_Interactable).position;
                m_CarryUntil = Time.unscaledTime + m_PokeTimeout;
                Model.Carry();
                return;
            }
            if (MRInteractorRay.TryGet(m_DragInteractor, m_Interactable, m_TouchDown, m_DragFar, out var ray)) Drop(ray);
            else Cancel();
        }

        void Drag()
        {
            ShowDragged();
            if (!Model.IsDragging) return;
            if (m_DragInteractor == null || (m_DragInteractor is UnityEngine.Object o && o == null)) { Cancel(); return; }
            if (!MRInteractorRay.TryGet(m_DragInteractor, m_Interactable, m_TouchDown, m_DragFar, out var ray)) return;
            TileDragged?.Invoke(Model.Dragged, ray);
            if (!Model.IsCarried) return;
            if (Time.unscaledTime > m_CarryUntil) { Cancel(); return; }
            var tip = m_DragInteractor.GetAttachTransform(m_Interactable).position;
            var moved = Vector3.Distance(tip, m_LastTip);
            m_LastTip = tip;
            if (Model.CarryStep(Vector3.Distance(tip, m_CarryFrom), moved, Time.unscaledDeltaTime, m_PokeMinAway, m_PokeStill, m_PokeDwell))
                Drop(ray);
        }

        void Drop(Ray ray)
        {
            var tile = Model.EndDrag();
            m_DragInteractor = null;
            ShowDragged();
            if (tile != null) TileDropped?.Invoke(tile, ray);
        }

        void Cancel()
        {
            var was = Model.IsDragging;
            Model.CancelDrag();
            m_DragInteractor = null;
            ShowDragged();
            if (was) DragCancelled?.Invoke();
        }

        /// <summary>Slot of the tile under this world point on the panel, -1 if none.</summary>
        int SlotAt(Vector3 world)
        {
            // Panel coordinates are the document's local plane (1 unit = 100 px), centred, y up (as in MRPokeClick).
            var local = transform.InverseTransformPoint(world);
            var picked = m_Document.runtimePanel.Pick(new Vector2(local.x, local.y));
            for (var e = picked; e != null; e = e.parent)
                if (e.ClassListContains("mr-tile") && e.userData is int slot)
                    return slot;
            return -1;
        }

        /// <summary>Test / tooling entry: drops the tile of this slot along a ray, as a release would.</summary>
        public bool DropSlot(int slot, Ray ray)
        {
            if (!Model.BeginDrag(slot)) return false;
            Drop(ray);
            return true;
        }
    }
}
