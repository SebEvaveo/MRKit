using System;
using System.Collections.Generic;
using System.Diagnostics;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Evaveo.MRKit.Net.Tests
{
    /// <summary>
    /// Des casques entiers (<see cref="NetSession"/>) sur de vraies connexions de ce PC : deux groupes sur la même XP, départ
    /// et retour de celui qui guide, casque isolé. Un casque « retiré » n'est plus animé, comme une app en pause.
    /// </summary>
    public class PartySessionTests
    {
        sealed class Headset
        {
            public NetSession Net;
            public bool Worn = true;
            public string Get(string key)
            {
                var state = Net.Shared.State;
                return state != null && state.TryGet(key, out var v) ? v : null;
            }
        }

        readonly List<Headset> m_All = new List<Headset>();
        string m_Service;

        [SetUp]
        public void SetUp() => m_Service = "test-" + Guid.NewGuid().ToString("N");

        [TearDown]
        public void TearDown()
        {
            foreach (var h in m_All) h.Net.Dispose();
            m_All.Clear();
        }

        // Port TCP libre pour chacun (tous les casques sont sur ce PC) ; délais courts.
        Headset New()
        {
            var h = new Headset
            {
                Net = new NetSession(m_Service, new NetSettings
                {
                    HostLostSeconds = 1.5f, HostSilenceSeconds = 1.5f, MinTakeover = 0.2f, MaxTakeover = 0.6f, TcpPort = 0,
                }, null, null, null),
            };
            m_All.Add(h);
            return h;
        }

        bool Run(Func<bool> until, float seconds)
        {
            var clock = Stopwatch.StartNew();
            var last = 0.0;
            while (clock.Elapsed.TotalSeconds < seconds)
            {
                System.Threading.Thread.Sleep(10);
                var now = clock.Elapsed.TotalSeconds;
                foreach (var h in m_All)
                    if (h.Worn) h.Net.Tick((float)(now - last));
                last = now;
                if (until()) return true;
            }
            return until();
        }

        static readonly PartyTag k_Blue = new PartyTag(1001, 0);
        static readonly PartyTag k_Red = new PartyTag(2002, 1);

        [Test]
        public void TwoGroupsOnTheSameXp_NeverMix()
        {
            var blue = New(); var red = New(); var blueGuest = New(); var redGuest = New();
            blue.Net.Open(k_Blue);
            red.Net.Open(k_Red);
            blueGuest.Net.Join(k_Blue, false);
            redGuest.Net.Join(k_Red, false);
            Assert.IsTrue(Run(() => blueGuest.Net.Joined && redGuest.Net.Joined, 8f), "chaque invité rejoint une partie");

            blue.Net.Host.Set("xp.step", "bleu");
            red.Net.Host.Set("xp.step", "rouge");
            Assert.IsTrue(Run(() => blueGuest.Get("xp.step") != null && redGuest.Get("xp.step") != null, 3f));
            Run(() => false, 2f);   // Deux balises de plus : personne ne cède la place à l'autre groupe.
            Assert.AreEqual("bleu", blueGuest.Get("xp.step"));
            Assert.AreEqual("rouge", redGuest.Get("xp.step"));
            Assert.AreEqual((NetRole.Host, NetRole.Host), (blue.Net.Role, red.Net.Role));
            Assert.AreEqual((2, 2), (blue.Net.Headsets, red.Net.Headsets));
        }

        [Test]
        public void TheGuideComesBack_WithTheGroupsState_AndLeadsAgain()
        {
            var guide = New(); var guest = New();
            guide.Net.Open(k_Blue);
            guide.Net.Guide = true;
            guest.Net.Join(k_Blue, false);
            Assert.IsTrue(Run(() => guest.Net.Joined, 8f));
            guide.Net.Host.Set("xp.step", "un");
            Assert.IsTrue(Run(() => guest.Get("xp.step") == "un", 3f));

            guide.Worn = false;
            Assert.IsTrue(Run(() => guest.Net.Host != null, 8f), "l'invité reprend");
            Assert.IsFalse(guest.Net.Shared.ChosePresenter, "sans mener la séance");
            guest.Net.Host.Set("xp.step", "deux");

            guide.Worn = true;
            Assert.IsTrue(Run(() => guide.Net.Host != null && guide.Get("xp.step") == "deux" && guest.Net.Participant != null && guest.Net.Joined
                                    && guest.Net.Participant.HostToken == guide.Net.Host.Token, 10f),
                $"guide={guide.Net.Role}/{guide.Get("xp.step")} guest={guest.Net.Role}/{guest.Get("xp.step")}");
            Assert.IsTrue(guide.Net.Shared.ChosePresenter);
            Assert.AreEqual("deux", guest.Get("xp.step"), "le groupe n'a pas reculé");
        }

        [Test]
        public void ACreatorWhoDoesNotLead_ComesBackAsAGuest()
        {
            var creator = New(); var guest = New();
            creator.Net.Open(k_Blue);
            guest.Net.Join(k_Blue, false);
            Assert.IsTrue(Run(() => guest.Net.Joined, 8f));
            creator.Worn = false;
            Assert.IsTrue(Run(() => guest.Net.Host != null, 8f));
            guest.Net.Host.Set("xp.step", "deux");
            creator.Worn = true;
            Assert.IsTrue(Run(() => creator.Net.Participant != null && creator.Get("xp.step") == "deux", 8f));
            Run(() => false, 1.5f);
            Assert.AreEqual((NetRole.Participant, NetRole.Host), (creator.Net.Role, guest.Net.Role));
        }

        [Test]
        public void TwoOrphans_EndUpWithOneHost()
        {
            var host = New(); var a = New(); var b = New();
            host.Net.Open(k_Blue);
            a.Net.Join(k_Blue, false);
            b.Net.Join(k_Blue, false);
            Assert.IsTrue(Run(() => a.Net.Joined && b.Net.Joined, 8f));
            host.Net.Host.Set("xp.step", "un");
            Assert.IsTrue(Run(() => a.Get("xp.step") == "un" && b.Get("xp.step") == "un", 3f));
            host.Worn = false;
            Assert.IsTrue(Run(() => ((a.Net.Host != null && a.Net.Headsets == 2) || (b.Net.Host != null && b.Net.Headsets == 2))
                                    && a.Get("xp.step") == "un" && b.Get("xp.step") == "un", 15f),
                $"a={a.Net.Role}/{a.Get("xp.step")} b={b.Net.Role}/{b.Get("xp.step")}");
        }

        [Test]
        public void JoiningAPartyThatIsGone_NeverOpensOne()
        {
            var guest = New();
            guest.Net.Join(k_Blue, false);
            Run(() => false, 3f);
            Assert.IsNull(guest.Net.Host);
            Assert.IsFalse(guest.Net.Joined);
            guest.Net.Leave();
            Assert.AreEqual(NetRole.Solo, guest.Net.Role);
            guest.Net.Open(k_Red);
            Assert.AreEqual(NetRole.Host, guest.Net.Role, "une autre partie peut s'ouvrir ensuite");
        }
    }
}
