using System.Linq;
using NUnit.Framework;

namespace Evaveo.MRKit.UI.Tests
{
    public sealed class MRCatalogPanelModelTests
    {
        static MRCatalogPanelModel.Tile[] Tiles(int n, string prefix = "t") =>
            Enumerable.Range(0, n).Select(i => new MRCatalogPanelModel.Tile { Label = prefix + i, Data = i }).ToArray();

        static MRCatalogPanelModel Model(int perPage = 4)
        {
            var m = new MRCatalogPanelModel { TilesPerPage = perPage };
            m.SetTabs(new[] { "A", "B" });
            m.SetTiles(0, Tiles(10, "a"));
            m.SetTiles(1, Tiles(2, "b"));
            return m;
        }

        [Test]
        public void SetTabsShowsFirstTabWithoutNotifying()
        {
            var m = new MRCatalogPanelModel();
            var changed = 0;
            m.TabChanged += _ => changed++;
            m.SetTabs(new[] { "A", "B" });
            Assert.AreEqual(0, m.ActiveTab);
            Assert.AreEqual(0, changed);
            m.SetTabs(new string[0]);
            Assert.AreEqual(-1, m.ActiveTab);
            Assert.AreEqual(0, m.TabTiles.Count);
            Assert.AreEqual(1, m.PageCount);
        }

        [Test]
        public void SelectTabNotifiesResetsPageAndRejectsInvalid()
        {
            var m = Model();
            var got = -1;
            m.TabChanged += t => got = t;
            Assert.IsTrue(m.NextPage());
            Assert.IsTrue(m.SelectTab(1));
            Assert.AreEqual(1, got);
            Assert.AreEqual(0, m.Page);
            Assert.AreEqual("b0", m.TabTiles[0].Label);
            Assert.IsFalse(m.SelectTab(1));
            Assert.IsFalse(m.SelectTab(2));
            Assert.IsFalse(m.SelectTab(-1));
        }

        [Test]
        public void PagesSplitTilesAndSlotsMapToTabIndices()
        {
            var m = Model(4);
            Assert.AreEqual(3, m.PageCount);
            Assert.AreEqual(4, m.SlotsOnPage);
            Assert.IsFalse(m.PreviousPage());
            Assert.IsTrue(m.NextPage());
            Assert.AreEqual(5, m.TileAt(1));
            Assert.IsTrue(m.NextPage());
            Assert.AreEqual(2, m.SlotsOnPage);
            Assert.AreEqual(9, m.TileAt(1));
            Assert.AreEqual(-1, m.TileAt(2));
            Assert.AreEqual(-1, m.TileAt(-1));
            Assert.IsFalse(m.NextPage());
        }

        [Test]
        public void ShrinkingTilesClampsThePage()
        {
            var m = Model(4);
            m.NextPage();
            m.NextPage();
            m.SetTiles(0, Tiles(3));
            Assert.AreEqual(0, m.Page);
        }

        [Test]
        public void ToolsHaveOneActiveAndNotify()
        {
            var m = new MRCatalogPanelModel();
            var got = -1;
            m.ToolSelected += t => got = t;
            m.SetTools(new[] { "Objets", "Mur" }, 0);
            Assert.AreEqual(0, m.ActiveTool);
            Assert.AreEqual(-1, got);
            Assert.IsTrue(m.SelectTool(1));
            Assert.AreEqual(1, m.ActiveTool);
            Assert.AreEqual(1, got);
            Assert.IsFalse(m.SelectTool(2));
            Assert.AreEqual(1, m.ActiveTool);
            m.SetTools(new[] { "x" }, 5);
            Assert.AreEqual(-1, m.ActiveTool);
        }

        [Test]
        public void DragReturnsTheTileOfTheSlotOnTheCurrentPage()
        {
            var m = Model(4);
            m.NextPage();
            Assert.IsTrue(m.BeginDrag(2));
            Assert.IsFalse(m.BeginDrag(0), "one drag at a time");
            Assert.AreEqual(6, m.DraggedTile);
            Assert.AreEqual("a6", m.Dragged.Label);
            var tile = m.EndDrag();
            Assert.AreEqual(6, tile.Data);
            Assert.IsFalse(m.IsDragging);
            Assert.IsNull(m.EndDrag());
        }

        [Test]
        public void DragOnEmptySlotIsRefusedAndTabChangeCancels()
        {
            var m = Model(4);
            m.SelectTab(1);
            Assert.IsFalse(m.BeginDrag(3));
            Assert.IsTrue(m.BeginDrag(0));
            m.SelectTab(0);
            Assert.IsFalse(m.IsDragging);
        }

        [Test]
        public void CarriedDropNeedsDistanceThenStillness()
        {
            var m = Model();
            m.BeginDrag(0);
            Assert.IsFalse(m.CarryStep(1f, 0f, 1f, 0.05f, 0.004f, 0.4f), "not carried yet");
            m.Carry();
            Assert.IsTrue(m.IsCarried);
            Assert.IsFalse(m.CarryStep(0.01f, 0f, 1f, 0.05f, 0.004f, 0.4f), "still too close to the panel");
            Assert.IsFalse(m.CarryStep(0.2f, 0.001f, 0.2f, 0.05f, 0.004f, 0.4f));
            Assert.IsFalse(m.CarryStep(0.2f, 0.05f, 0.2f, 0.05f, 0.004f, 0.4f), "moving resets the dwell");
            Assert.IsFalse(m.CarryStep(0.2f, 0.001f, 0.2f, 0.05f, 0.004f, 0.4f));
            Assert.IsTrue(m.CarryStep(0.2f, 0.001f, 0.2f, 0.05f, 0.004f, 0.4f));
            m.CancelDrag();
            Assert.IsFalse(m.IsCarried);
        }

        [Test]
        public void StructureChangedOnEveryVisibleChange()
        {
            var m = Model(4);
            var n = 0;
            m.StructureChanged += () => n++;
            m.NextPage();
            m.SelectTab(1);
            m.SetTools(new[] { "x" });
            m.SelectTool(0);
            m.SetTiles(1, Tiles(1));
            Assert.AreEqual(5, n);
        }
    }
}
