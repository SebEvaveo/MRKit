using System;
using System.Collections.Generic;

namespace Evaveo.MRKit.UI
{
    /// <summary>
    /// Pure state of a catalogue panel: tabs (categories), the tiles of each tab shown page by page, an optional row
    /// of tools (one active at a time) and the drag of a tile out of the panel. No Unity types, so it is tested without
    /// a scene; <see cref="MRCatalogPanel"/> only draws it and feeds it the interactors.
    /// </summary>
    public sealed class MRCatalogPanelModel
    {
        public sealed class Tile
        {
            public string Label = "";
            /// <summary>Optional picture (a Texture2D or a Sprite for the view; null: the label alone).</summary>
            public object Icon;
            /// <summary>What the XP wants back when the tile is dropped (catalogue entry…).</summary>
            public object Data;
        }

        readonly List<string> m_Tabs = new();
        readonly List<List<Tile>> m_Tiles = new();
        readonly List<string> m_Tools = new();
        int m_TilesPerPage = 8;
        float m_CarryStill;

        public string Title { get; set; } = "";
        public IReadOnlyList<string> Tabs => m_Tabs;
        public IReadOnlyList<string> Tools => m_Tools;
        public int ActiveTab { get; private set; } = -1;
        public int ActiveTool { get; private set; } = -1;
        public int Page { get; private set; }

        public int TilesPerPage
        {
            get => m_TilesPerPage;
            set { m_TilesPerPage = Math.Max(1, value); Page = Math.Min(Page, PageCount - 1); StructureChanged?.Invoke(); }
        }

        /// <summary>Tiles of the active tab (empty when there is no tab).</summary>
        public IReadOnlyList<Tile> TabTiles => ActiveTab >= 0 && ActiveTab < m_Tiles.Count ? m_Tiles[ActiveTab] : Array.Empty<Tile>();

        public int PageCount => Math.Max(1, (TabTiles.Count + m_TilesPerPage - 1) / m_TilesPerPage);

        /// <summary>Index (in the active tab) of the tile drawn in this slot of the page, -1 if the slot is empty.</summary>
        public int TileAt(int slot)
        {
            if (slot < 0 || slot >= m_TilesPerPage) return -1;
            var index = Page * m_TilesPerPage + slot;
            return index < TabTiles.Count ? index : -1;
        }

        public int SlotsOnPage => Math.Max(0, Math.Min(m_TilesPerPage, TabTiles.Count - Page * m_TilesPerPage));

        /// <summary>Tabs, tiles, tools or page changed: the view rebuilds.</summary>
        public event Action StructureChanged;
        /// <summary>The user picked another tab (not raised by <see cref="SetTabs"/>).</summary>
        public event Action<int> TabChanged;
        /// <summary>The user picked a tool.</summary>
        public event Action<int> ToolSelected;

        public void SetTabs(IList<string> labels)
        {
            m_Tabs.Clear();
            m_Tiles.Clear();
            foreach (var label in labels ?? Array.Empty<string>())
            {
                m_Tabs.Add(label ?? "");
                m_Tiles.Add(new List<Tile>());
            }
            ActiveTab = m_Tabs.Count > 0 ? 0 : -1;
            Page = 0;
            CancelDrag();
            StructureChanged?.Invoke();
        }

        public void SetTiles(int tab, IEnumerable<Tile> tiles)
        {
            if (tab < 0 || tab >= m_Tiles.Count) return;
            m_Tiles[tab] = new List<Tile>(tiles ?? Array.Empty<Tile>());
            if (tab == ActiveTab) { Page = Math.Min(Page, PageCount - 1); CancelDrag(); }
            StructureChanged?.Invoke();
        }

        public IReadOnlyList<Tile> TilesOf(int tab) => tab >= 0 && tab < m_Tiles.Count ? m_Tiles[tab] : Array.Empty<Tile>();

        /// <summary>Shows this tab from its first page. False if invalid or already shown.</summary>
        public bool SelectTab(int tab, bool notify = true)
        {
            if (tab < 0 || tab >= m_Tabs.Count || tab == ActiveTab) return false;
            ActiveTab = tab;
            Page = 0;
            CancelDrag();
            StructureChanged?.Invoke();
            if (notify) TabChanged?.Invoke(tab);
            return true;
        }

        public bool NextPage() => GoToPage(Page + 1);
        public bool PreviousPage() => GoToPage(Page - 1);

        bool GoToPage(int page)
        {
            if (page < 0 || page >= PageCount || page == Page) return false;
            Page = page;
            StructureChanged?.Invoke();
            return true;
        }

        public void SetTools(IList<string> labels, int active = -1)
        {
            m_Tools.Clear();
            foreach (var label in labels ?? Array.Empty<string>()) m_Tools.Add(label ?? "");
            ActiveTool = active >= 0 && active < m_Tools.Count ? active : -1;
            StructureChanged?.Invoke();
        }

        /// <summary>Makes the tool active (one at a time). Re-picking the active tool notifies again (the XP may reset it).</summary>
        public bool SelectTool(int tool, bool notify = true)
        {
            if (tool < 0 || tool >= m_Tools.Count) return false;
            ActiveTool = tool;
            StructureChanged?.Invoke();
            if (notify) ToolSelected?.Invoke(tool);
            return true;
        }

        // ------------------------------------------------------------------------------------- drag

        /// <summary>Tile (index in the active tab) being dragged, -1 if none.</summary>
        public int DraggedTile { get; private set; } = -1;
        public bool IsDragging => DraggedTile >= 0;
        /// <summary>The drag has left the panel and follows a finger until it rests (see <see cref="CarryStep"/>).</summary>
        public bool IsCarried { get; private set; }

        /// <summary>Starts dragging the tile shown in this slot. False if the slot is empty or a drag is already on.</summary>
        public bool BeginDrag(int slot)
        {
            if (IsDragging) return false;
            var index = TileAt(slot);
            if (index < 0) return false;
            DraggedTile = index;
            IsCarried = false;
            m_CarryStill = 0f;
            return true;
        }

        /// <summary>The finger left the panel with the tile: the drop now waits for the finger to rest on the scene.</summary>
        public void Carry()
        {
            if (!IsDragging) return;
            IsCarried = true;
            m_CarryStill = 0f;
        }

        /// <summary>
        /// One frame of a carried drag. <paramref name="away"/>: distance from where the finger left the panel;
        /// <paramref name="moved"/>: distance moved since the last frame. True when the finger has gone at least
        /// <paramref name="minAway"/> and stayed within <paramref name="still"/> per frame for <paramref name="dwell"/>
        /// seconds: drop now.
        /// </summary>
        public bool CarryStep(float away, float moved, float dt, float minAway, float still, float dwell)
        {
            if (!IsCarried) return false;
            if (away < minAway || moved > still) { m_CarryStill = 0f; return false; }
            m_CarryStill += dt;
            return m_CarryStill >= dwell;
        }

        /// <summary>Ends the drag; returns the dropped tile (or null if no drag was on).</summary>
        public Tile EndDrag()
        {
            if (!IsDragging) return null;
            var tiles = TabTiles;
            var tile = DraggedTile < tiles.Count ? tiles[DraggedTile] : null;
            CancelDrag();
            return tile;
        }

        public void CancelDrag()
        {
            DraggedTile = -1;
            IsCarried = false;
            m_CarryStill = 0f;
        }

        /// <summary>The dragged tile (null if none).</summary>
        public Tile Dragged => IsDragging && DraggedTile < TabTiles.Count ? TabTiles[DraggedTile] : null;
    }
}
