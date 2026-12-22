using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Table.Tests
{
    /// <summary>Pilote de table factice : ce que l'étape demande, et une table qu'on fait apparaître à la main.</summary>
    public sealed class FakeTableDriver : ITableDriver
    {
        public bool OnTable { get; set; }
        public bool HasVrTable { get; set; }
        public int ScanRequests;
        public int VrPlacements;
        public readonly List<bool> FrontPlacements = new List<bool>();

        public void RequestScan() => ScanRequests++;

        public void PlaceInFront(bool fallbackTable) => FrontPlacements.Add(fallbackTable);

        public void PlaceOnVrTable() => VrPlacements++;
    }

    public class TableStepTests
    {
        const float k_Search = 6f;

        static string Text(string key) => "T:" + key;

        static StartupPipeline Run(TableStartup state, Action<Action<bool>> request, ITableDriver driver) =>
            new StartupPipeline(new IStartupStep[]
            {
                // Dans le désordre : la phase range « permissions » avant « table ».
                new TableStep(state, driver, k_Search, Text),
                new PermissionStep(state, request, Text),
            }, new ExitPolicy(), 20f);

        static StartupPipeline Granted(FakeTableDriver driver) => Run(new TableStartup(), answer => answer(true), driver);

        [Test]
        public void Permission_Refused_DoneWithoutScene()
        {
            var state = new TableStartup { SceneGranted = true };
            var driver = new FakeTableDriver();
            var pipeline = Run(state, answer => answer(false), driver);

            pipeline.Start();

            Assert.IsFalse(state.SceneGranted);
            CollectionAssert.AreEqual(new[] { false }, driver.FrontPlacements, "refus : plateau devant, sans table de repli");
            Assert.IsTrue(pipeline.Finished, "aucun clic demandé");
        }

        [Test]
        public void Permission_Skip_DoneWithoutScene()
        {
            var state = new TableStartup();
            var driver = new FakeTableDriver();
            var asks = new List<Action<bool>>();
            var pipeline = Run(state, asks.Add, driver);

            pipeline.Start();
            Assert.AreEqual(1, asks.Count);
            Assert.AreEqual("permissions", pipeline.Current.Id);
            Assert.AreEqual("T:kit.welcome.permission", pipeline.StatusText);

            pipeline.Tick(20.1f);   // Dialogue jamais répondu : les sorties sont proposées.
            CollectionAssert.AreEqual(new[] { "retry", "skip" }, Ids(pipeline.OfferedExits));
            pipeline.ChooseExit("retry");
            Assert.AreEqual(2, asks.Count, "retry redemande");
            Assert.AreEqual("permissions", pipeline.Current.Id);

            pipeline.Tick(20.1f);
            pipeline.ChooseExit("skip");
            Assert.IsFalse(state.SceneGranted);
            CollectionAssert.AreEqual(new[] { false }, driver.FrontPlacements);
            Assert.IsTrue(pipeline.Finished);

            asks[0](true);   // Réponse tardive : l'étape est finie, rien ne change.
            Assert.IsFalse(state.SceneGranted);
        }

        sealed class FakeHeight : ITableHeightCheck
        {
            public bool Needed { get; set; } = true;
            public float Progress { get; set; }
            public void Skip() => Needed = false;
        }

        [Test]
        public void Table_Found_WaitsForTheHand_WithoutGettingStuck()
        {
            var driver = new FakeTableDriver { OnTable = true };
            var height = new FakeHeight();
            var state = new TableStartup { SceneGranted = true };
            var pipeline = new StartupPipeline(new IStartupStep[] { new TableStep(state, driver, k_Search, Text, height) }, new ExitPolicy(), 20f);
            pipeline.Start();
            Assert.AreEqual("T:kit.height.hand", pipeline.StatusText);
            height.Progress = 0.5f;
            pipeline.Tick(0.1f);
            Assert.AreEqual("T:kit.height.hold", pipeline.StatusText);
            height.Progress = 0f;
            pipeline.Tick(60f);
            Assert.AreEqual("table", pipeline.Current.Id);
            Assert.AreEqual(0, pipeline.OfferedExits.Count, "attendre la main n'est pas un blocage");
            Assert.AreEqual(0, driver.FrontPlacements.Count);
            height.Skip();
            pipeline.Tick(0.1f);
            Assert.IsTrue(pipeline.Finished);
        }

        [Test]
        public void Table_Found_Done()
        {
            var driver = new FakeTableDriver();
            var pipeline = Granted(driver);
            pipeline.Start();
            Assert.AreEqual("table", pipeline.Current.Id);
            Assert.AreEqual(StartupPhase.Space, pipeline.Current.Phase);
            Assert.AreEqual("T:anchor.look", pipeline.StatusText);

            pipeline.Tick(1f);
            Assert.IsFalse(pipeline.Finished);

            driver.OnTable = true;
            pipeline.Tick(0.1f);

            Assert.IsTrue(pipeline.Finished);
            CollectionAssert.IsEmpty(driver.FrontPlacements);
            Assert.AreEqual(0, driver.VrPlacements);
        }

        [Test]
        public void Table_MissTwice_RetryThenFront()
        {
            var driver = new FakeTableDriver();
            var pipeline = Granted(driver);
            pipeline.Start();

            pipeline.Tick(k_Search + 0.1f);   // 1er manque.
            Assert.AreEqual(StepState.Failed, pipeline.CurrentState);
            Assert.AreEqual("T:anchor.notfound", pipeline.StatusText);
            CollectionAssert.AreEqual(new[] { "retry", "front", "virtual" }, Ids(pipeline.OfferedExits));
            CollectionAssert.IsEmpty(driver.FrontPlacements);

            pipeline.ChooseExit("retry");
            Assert.AreEqual(1, driver.ScanRequests);
            Assert.AreEqual(StepState.Running, pipeline.CurrentState);
            pipeline.Tick(k_Search - 1f);   // Chrono remis à 0 par retry.
            Assert.IsFalse(pipeline.Finished);

            pipeline.Tick(1.1f);   // 2e manque : devant.
            CollectionAssert.AreEqual(new[] { false }, driver.FrontPlacements);
            Assert.IsTrue(pipeline.Finished);
        }

        [Test]
        public void Table_FrontExit_EndsTheStep()
        {
            var driver = new FakeTableDriver();
            var pipeline = Granted(driver);
            pipeline.Start();
            pipeline.Tick(k_Search + 0.1f);

            pipeline.ChooseExit("front");

            CollectionAssert.AreEqual(new[] { false }, driver.FrontPlacements);
            Assert.IsTrue(pipeline.Finished);
        }

        [Test]
        public void Table_VirtualExit_AsksFallbackTable()
        {
            var driver = new FakeTableDriver();
            var pipeline = Granted(driver);
            pipeline.Start();
            pipeline.Tick(k_Search + 0.1f);

            pipeline.ChooseExit("virtual");

            CollectionAssert.AreEqual(new[] { true }, driver.FrontPlacements);
            Assert.IsTrue(pipeline.Finished);
        }

        [Test]
        public void Table_VrTable_PlacedOnIt()
        {
            var state = new TableStartup();
            var driver = new FakeTableDriver { HasVrTable = true };
            var pipeline = Run(state, answer => answer(false), driver);   // VR : pas d'autorisation de scène.

            pipeline.Start();

            Assert.AreEqual(1, driver.VrPlacements);
            CollectionAssert.IsEmpty(driver.FrontPlacements);
            Assert.IsTrue(pipeline.Finished);
        }

        [Test]
        public void Exits_Labels_FollowTextFunction()
        {
            var prefix = "A:";
            var state = new TableStartup();
            var table = new TableStep(state, new FakeTableDriver(), k_Search, key => prefix + key);
            var permission = new PermissionStep(state, answer => { }, key => prefix + key);

            prefix = "B:";   // La table de traduction arrive après la construction.

            CollectionAssert.AreEqual(new[] { "B:anchor.retry", "B:kit.exit.front", "B:anchor.virtual" },
                new[] { table.Exits[0].Label, table.Exits[1].Label, table.Exits[2].Label });
            CollectionAssert.AreEqual(new[] { "B:anchor.retry", "B:kit.exit.skip" },
                new[] { permission.Exits[0].Label, permission.Exits[1].Label });
        }

        static List<string> Ids(IReadOnlyList<StepExit> exits)
        {
            var ids = new List<string>();
            foreach (var e in exits) ids.Add(e.Id);
            return ids;
        }
    }
}
