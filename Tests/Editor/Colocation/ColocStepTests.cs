using System;
using System.Collections.Generic;
using Evaveo.MRKit.Core.Modules;
using Evaveo.MRKit.Net;
using Evaveo.MRKit.Table;
using Evaveo.MRKit.Table.Tests;
using NUnit.Framework;

namespace Evaveo.MRKit.Colocation.Tests
{
    /// <summary>Étape « coloc » (portée des anciens tests du flux d'accueil : AfterRole, ColocalisationReported, JoinUnaligned).</summary>
    public class ColocStepTests
    {
        const float k_Stall = 20f;

        static string Text(string key) => "T:" + key;

        sealed class Calls
        {
            public int Reorients;
        }

        static ColocStep Step(NetRole role, bool onTable, Calls calls = null)
        {
            calls ??= new Calls();
            return new ColocStep(() => role, () => onTable, Text, () => calls.Reorients++);
        }

        static StartupPipeline Run(ColocStep step, ExitPolicy policy = null) =>
            new StartupPipeline(new IStartupStep[] { step }, policy ?? new ExitPolicy(), k_Stall);

        /// <summary>Contenu factice : fini dès qu'il commence.</summary>
        sealed class FakeContent : IStartupStep
        {
            public int Begins;
            public string Id => "content";
            public StartupPhase Phase => StartupPhase.Content;
            public IReadOnlyList<StepExit> Exits { get; } = new[] { new StepExit("restart", "restart") };

            public void Begin(StepHandle handle)
            {
                Begins++;
                handle.Done();
            }

            public void Tick(float dt) { }

            public void TakeExit(string exitId) { }
        }

        [Test]
        public void Host_CornersPinched_Done()
        {
            var step = Step(NetRole.Host, onTable: true);
            var pipeline = Run(step);
            pipeline.Start();
            Assert.AreEqual("coloc", pipeline.Current.Id);
            Assert.AreEqual(StartupPhase.Placement, pipeline.Current.Phase);
            Assert.IsFalse(pipeline.Finished, "les coins de la table restent à pincer");

            step.Reported(ColocalisationStatus.Resolved);   // Deux coins pincés : plateau posé.

            Assert.IsTrue(pipeline.Finished);
            Assert.IsTrue(step.ShowSharedBoard);
            Assert.IsFalse(step.Unaligned);
        }

        [Test]
        public void Participant_BlockedUntilResolved_NeverShowsSharedBoard()
        {
            var step = Step(NetRole.Participant, onTable: true);
            var pipeline = Run(step);
            pipeline.Start();
            foreach (var status in new[] { ColocalisationStatus.Waiting, ColocalisationStatus.Ambiguous,
                         ColocalisationStatus.NoMatch, ColocalisationStatus.NotEnoughWalls })
            {
                step.Reported(status);
                Assert.IsFalse(pipeline.Finished, status.ToString());
                Assert.IsFalse(step.ShowSharedBoard, status.ToString());
            }

            step.Reported(ColocalisationStatus.Resolved);
            Assert.IsTrue(pipeline.Finished);
            Assert.IsTrue(step.ShowSharedBoard);

            // Perdu à nouveau une fois fini : plateau caché de nouveau, jamais deviné.
            step.Reported(ColocalisationStatus.Ambiguous);
            Assert.IsTrue(pipeline.Finished);
            Assert.IsFalse(step.ShowSharedBoard);
        }

        [Test]
        public void Participant_FailedMatch_OffersSolo()
        {
            var step = Step(NetRole.Participant, onTable: true);
            var pipeline = Run(step);
            pipeline.Start();

            step.Reported(ColocalisationStatus.NotEnoughWalls);

            Assert.AreEqual(StepState.Failed, pipeline.CurrentState);
            Assert.AreEqual("T:anchor.notfound", pipeline.StatusText);
            CollectionAssert.Contains(Ids(pipeline.OfferedExits), "solo");

            pipeline.ChooseExit("solo");

            Assert.IsTrue(pipeline.Finished);
            Assert.IsTrue(step.Unaligned);
            Assert.IsFalse(step.ShowSharedBoard, "sa propre table, pas celle de l'hôte");
        }

        [Test]
        public void Host_MatchReport_NeverFails()
        {
            var step = Step(NetRole.Host, onTable: true);
            var pipeline = Run(step);
            pipeline.Start();

            foreach (var status in new[] { ColocalisationStatus.NotEnoughWalls, ColocalisationStatus.NoMatch,
                         ColocalisationStatus.Ambiguous })
            {
                step.Reported(status);
                Assert.AreEqual(StepState.Running, pipeline.CurrentState, status.ToString());
                CollectionAssert.IsEmpty(pipeline.OfferedExits, status.ToString());
            }
            Assert.IsFalse(pipeline.Finished);
        }

        [Test]
        public void Skip_WhenSoloOrBoardInFront()
        {
            var cases = new[]
            {
                (NetRole.Solo, true), (NetRole.Host, false), (NetRole.Participant, false),
            };
            foreach (var (role, onTable) in cases)
            {
                var pipeline = Run(Step(role, onTable));
                pipeline.Start();
                Assert.IsTrue(pipeline.Finished, $"{role}, sur table {onTable} : rien à pincer, rien à attendre");
            }
        }

        [Test]
        public void Coloc_Waiting_StallsToExits()
        {
            var calls = new Calls();
            var step = Step(NetRole.Participant, onTable: true, calls);
            var policy = new ExitPolicy();
            policy.Allow("coloc", "solo", "retry", "back");
            var pipeline = Run(step, policy);
            pipeline.Start();

            step.Reported(ColocalisationStatus.Waiting);   // La référence de l'hôte ne vient jamais.
            pipeline.Tick(19f);
            CollectionAssert.IsEmpty(pipeline.OfferedExits);

            pipeline.Tick(1.1f);
            CollectionAssert.AreEqual(new[] { "solo", "retry", "back" }, Ids(pipeline.OfferedExits));

            pipeline.ChooseExit("retry");
            Assert.AreEqual(1, calls.Reorients);
            Assert.IsFalse(pipeline.Finished);

            pipeline.Tick(20.1f);
            pipeline.ChooseExit("back");
            Assert.AreEqual("coloc", pipeline.Current.Id, "seule étape : back ne recule pas, rien ne se recharge");
        }

        [Test]
        public void Coloc_SoloThenResolved_ClearsUnaligned()
        {
            var step = Step(NetRole.Participant, onTable: true);
            var changes = 0;
            step.UnalignedChanged += () => changes++;
            var pipeline = Run(step);
            pipeline.Start();
            step.Reported(ColocalisationStatus.NoMatch);
            pipeline.ChooseExit("solo");
            Assert.IsTrue(step.Unaligned);
            Assert.AreEqual(1, changes);

            step.Reported(ColocalisationStatus.Resolved);   // La table de l'hôte retrouvée plus tard.

            Assert.IsFalse(step.Unaligned);
            Assert.IsTrue(step.ShowSharedBoard);
            Assert.AreEqual(2, changes);
        }

        [Test]
        public void Pipeline_FrontTable_SkipsColoc_ReachesContent()
        {
            var state = new TableStartup { SceneGranted = true };
            var driver = new FakeTableDriver();
            var content = new FakeContent();
            var pipeline = new StartupPipeline(new IStartupStep[]
            {
                content,
                new ColocStep(() => NetRole.Participant, () => driver.OnTable, Text, () => { }),
                new TableStep(state, driver, 6f, Text),
            }, new ExitPolicy(), k_Stall);
            pipeline.Start();
            Assert.AreEqual("table", pipeline.Current.Id);

            pipeline.Tick(6.1f);   // Pas de table.
            pipeline.ChooseExit("front");

            CollectionAssert.AreEqual(new[] { false }, driver.FrontPlacements);
            Assert.AreEqual(1, content.Begins);
            Assert.IsTrue(pipeline.Finished);
        }

        [Test]
        public void Exits_Labels_FollowTextFunction()
        {
            var prefix = "A:";
            var step = new ColocStep(() => NetRole.Participant, () => true, key => prefix + key, () => { });

            prefix = "B:";   // La table de traduction arrive après la construction.

            CollectionAssert.AreEqual(new[] { "B:anchor.retry", "B:kit.exit.solo", "B:kit.exit.back" },
                new[] { step.Exits[0].Label, step.Exits[1].Label, step.Exits[2].Label });
        }

        static List<string> Ids(IReadOnlyList<StepExit> exits)
        {
            var ids = new List<string>();
            foreach (var e in exits) ids.Add(e.Id);
            return ids;
        }
    }
}
