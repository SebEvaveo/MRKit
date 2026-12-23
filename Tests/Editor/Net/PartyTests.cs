using System.Collections.Generic;
using System.Linq;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Net.Tests
{
    /// <summary>Balises, jetons et menu des parties : logique pure.</summary>
    public class PartyTests
    {
        static string Beacon(long id, long token, int headsets = 1, string service = "xp", bool started = false) =>
            PartyBeacon.Encode(service, new PartyInfo(new PartyTag(id, 2), token, 47802, headsets, started));

        [Test]
        public void Beacon_RoundTrips()
        {
            Assert.IsTrue(PartyBeacon.TryParse(Beacon(7, 99, 3, started: true), "xp", out var p));
            Assert.AreEqual((7L, 2, 99L, 47802, 3, true), (p.Tag.Id, p.Tag.Color, p.Token, p.Port, p.Headsets, p.Started));
            Assert.IsFalse(PartyBeacon.TryParse(Beacon(7, 99), "other", out _), "une autre XP");
        }

        [Test]
        public void Beacon_WithoutParty_KeepsTheOldFourFields()
        {
            Assert.AreEqual("GMLAN|xp|5|47802", Beacon(0, 5));
            Assert.IsTrue(PartyBeacon.TryParse("GMLAN|xp|5|47802", "xp", out var p));
            Assert.AreEqual(0, p.Tag.Id);
        }

        [TestCase("")]
        [TestCase("GMLAN|xp|5")]
        [TestCase("GMLAN|xp|5|47802|0|1|1|0")]
        [TestCase("GMLAN|xp|5|47802|x|1|1|0")]
        public void Beacon_RejectsGarbage(string text) => Assert.IsFalse(PartyBeacon.TryParse(text, "xp", out _));

        [Test]
        public void Token_ALaterTermAlwaysWins()
        {
            for (var i = 0; i < 200; i++)
            {
                Assert.Greater(NetToken.New(false, 2), NetToken.New(true, 1), "le remplaçant garde l'état du groupe");
                Assert.Greater(NetToken.New(true, 2), NetToken.New(false, 2));
            }
            Assert.AreEqual(3, NetToken.Term(NetToken.New(true, 3)));
            Assert.Greater(NetToken.New(true, NetToken.MaxTerm + 5), 0L);
        }

        [Test]
        public void Beats_TheGroupWinsOverAHeadsetAlone()
        {
            PartyBeacon.TryParse(Beacon(7, NetToken.New(false, 1), headsets: 3), "xp", out var group);
            PartyBeacon.TryParse(Beacon(7, NetToken.New(false, 5), headsets: 1), "xp", out var alone);
            Assert.IsTrue(group.Beats(alone.Token, alone.Headsets));
            Assert.IsFalse(alone.Beats(group.Token, group.Headsets));
        }

        [Test]
        public void Browser_ListsEachPartyOnce_AndForgetsTheSilentOnes()
        {
            var now = 0L;
            var browser = new PartyBrowser("xp", now: () => now);
            browser.Hear(Beacon(1, 10));
            browser.Hear(Beacon(2, 20, 4));
            browser.Hear(Beacon(1, 30));          // reprise dans la partie 1 : le plus haut jeton la représente
            browser.Hear(Beacon(1, 10));
            browser.Hear(Beacon(3, 5, service: "other"));
            browser.Hear("GMLAN|xp|5|47802");     // ancien Kit : pas une partie
            CollectionAssert.AreEqual(new long[] { 1, 2 }, browser.Parties.Select(p => p.Tag.Id));
            Assert.AreEqual(30, browser.Parties[0].Token);

            now = PartyBrowser.KeepMs;
            browser.Hear(Beacon(2, 20, 4));
            now = PartyBrowser.KeepMs + 1;
            CollectionAssert.AreEqual(new long[] { 2 }, browser.Parties.Select(p => p.Tag.Id));
        }

        // ------------------------------------------------------------------ menu

        sealed class FakeNet : IPartyNet
        {
            public readonly List<string> Calls = new List<string>();
            public List<PartyInfo> Open = new List<PartyInfo>();
            public bool Online { get; set; } = true;
            public bool Discovers { get; set; } = true;
            public IReadOnlyList<PartyInfo> Parties => Open;
            public bool Joined { get; set; }
            public int Headsets { get; set; } = 1;
            public bool Guide { get; set; }
            public void Browse(bool on) => Calls.Add(on ? "browse" : "stop");
            public void Create(PartyTag party) => Calls.Add("create " + party.Color);
            public void Join(PartyTag party) => Calls.Add("join " + party.Id);
            public void JoinOrCreate() => Calls.Add("group");
            public void Launched() => Calls.Add("launched");
            public void Leave() => Calls.Add("leave");
        }

        static (RoleStep step, StartupPipeline pipeline, FakeNet net) Menu(bool canGuide = true)
        {
            var net = new FakeNet();
            var step = new RoleStep(k => k, false, net, canGuide);
            var pipeline = new StartupPipeline(new IStartupStep[] { step }, new ExitPolicy(), 20f);
            pipeline.Start();
            return (step, pipeline, net);
        }

        static PartyInfo Info(long id, int color) => new PartyInfo(new PartyTag(id, color), 1, 1, 2, true);

        [Test]
        public void Menu_Create_WaitsInTheLobby_ThenHosts()
        {
            var (step, pipeline, net) = Menu();
            for (var c = 0; c < PartyTexts.Colors - 1; c++) net.Open.Add(Info(c + 1, c));   // une seule couleur libre
            step.Create();
            Assert.AreEqual(PartyScreen.Lobby, step.Screen);
            CollectionAssert.Contains(net.Calls, "create " + (PartyTexts.Colors - 1));
            Assert.IsFalse(pipeline.Finished);

            net.Headsets = 3;
            Assert.AreEqual(3, step.Current.Headsets);
            step.Guide = true;
            Assert.IsTrue(net.Guide);
            pipeline.Tick(60f);
            Assert.IsEmpty(pipeline.OfferedExits, "le menu attend, il n'est pas bloqué");

            step.Launch();
            Assert.IsTrue(pipeline.Finished);
            Assert.AreEqual(NetRole.Host, step.Chosen);
            CollectionAssert.Contains(net.Calls, "launched");
        }

        [Test]
        public void Menu_Join_FinishesOnlyOnceConnected()
        {
            var (step, pipeline, net) = Menu();
            net.Open.Add(Info(42, 1));
            step.Join(42);
            Assert.AreEqual(PartyScreen.Joining, step.Screen);
            pipeline.Tick(1f);
            Assert.IsFalse(pipeline.Finished);
            net.Joined = true;
            pipeline.Tick(0.1f);
            Assert.IsTrue(pipeline.Finished);
            Assert.AreEqual(NetRole.Participant, step.Chosen);
        }

        [Test]
        public void Menu_JoinWithoutAnswer_ComesBackAndSaysWhy()
        {
            var (step, pipeline, net) = Menu();
            net.Open.Add(Info(42, 1));
            step.Join(42);
            net.Calls.Clear();
            pipeline.Tick(RoleStep.JoinTimeoutSeconds + 0.1f);
            Assert.AreEqual(PartyScreen.Choose, step.Screen);
            Assert.AreEqual("kit.party.failed", step.Problem);
            CollectionAssert.AreEqual(new[] { "leave", "browse" }, net.Calls);
            Assert.IsFalse(pipeline.Finished);
        }

        [Test]
        public void Menu_Cancel_LeavesTheParty()
        {
            var (step, _, net) = Menu();
            step.Create();
            net.Calls.Clear();
            step.Cancel();
            Assert.AreEqual(PartyScreen.Choose, step.Screen);
            Assert.IsNull(step.Problem);
            CollectionAssert.AreEqual(new[] { "leave", "browse" }, net.Calls);
        }

        [Test]
        public void Menu_Offline_OnlySolo()
        {
            var (step, pipeline, net) = Menu();
            net.Open.Add(Info(42, 1));
            net.Online = false;
            Assert.IsEmpty(step.Parties);
            step.Create();
            step.Join(42);
            Assert.AreEqual(PartyScreen.Choose, step.Screen);
            step.Solo();
            Assert.IsTrue(pipeline.Finished);
            Assert.AreEqual(NetRole.Solo, step.Chosen);
        }

        [Test]
        public void Menu_SingleRole_NobodyGuides()
        {
            var (step, _, net) = Menu(canGuide: false);
            step.Create();
            step.Guide = true;
            Assert.IsFalse(net.Guide);
        }

        [Test]
        public void Texts_EveryPartyKeyIsNonEmpty()
        {
            foreach (var t in PartyTexts.All)
                Assert.IsFalse(string.IsNullOrEmpty(t.Value.en) || string.IsNullOrEmpty(t.Value.fr), t.Key);
            for (var c = 0; c < PartyTexts.Colors; c++)
                Assert.IsTrue(PartyTexts.All.ContainsKey("kit.party.table." + c));
        }
    }
}
