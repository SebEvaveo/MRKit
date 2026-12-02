using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Tests
{
    public sealed class BuildRecordTests
    {
        [Test]
        public void ScriptsOnlyNeedsSameSettingsAndSuccess()
        {
            Assert.IsFalse(BuildRecord.ScriptsOnlyAllowed(new List<BuildRecord>(), false, false), "no build yet");
            var history = new List<BuildRecord>
            {
                new() { Success = true, FastIl2cpp = false, Development = false },
                new() { Success = false, FastIl2cpp = true, Development = false },
            };
            Assert.IsTrue(BuildRecord.ScriptsOnlyAllowed(history, false, false), "the failed one is skipped");
            Assert.IsFalse(BuildRecord.ScriptsOnlyAllowed(history, true, false), "IL2CPP setting differs");
            Assert.IsFalse(BuildRecord.ScriptsOnlyAllowed(history, false, true), "development differs");
        }

        [Test]
        public void ParsesVrApiLines()
        {
            var lines = new[]
            {
                "11-02 20:57:01.001  3325 15943 I VrApi   : FPS=89/90,Prd=52ms,Tear=0,Early=147,Stale=0,Stale2/5/10/max=0/0/0/0,VSnc=1,GPU%=0.56,CPU%=0.56(W0.71),CFL=17.92/23.89",
                "some unrelated line",
                "11-02 20:57:02.001  3325 15943 I VrApi   : FPS=84/90,Prd=47ms,Tear=0,Early=114,Stale=3,Stale2/5/10/max=0/0/0/1,VSnc=1,GPU%=0.50,CPU%=0.33(W0.34),SF=0.60",
            };
            var p = PerfSample.Parse(lines);
            Assert.AreEqual(2, p.Lines);
            Assert.AreEqual(86.5, p.FpsAvg, 1e-6);
            Assert.AreEqual(84, p.FpsMin, 1e-6);
            Assert.AreEqual(53, p.GpuPct, 1e-6, "GPU% is a 0..1 fraction in the log, stored in percent");
            Assert.AreEqual(44.5, p.CpuPct, 1e-6);
            Assert.AreEqual(3, p.Stale, "stale frames are summed");
            Assert.AreEqual(0, PerfSample.Parse(new[] { "nothing" }).Lines);
        }

        [Test]
        public void HistoryRoundTrip()
        {
            var id = "TestHistoryXp";
            var dir = System.IO.Path.GetDirectoryName(BuildHistory.PathOf(id));
            try
            {
                BuildHistory.Save(id, new List<BuildRecord>());
                BuildHistory.Append(id, new BuildRecord { Version = "0.1.0", Seconds = 12.5, Success = true, Perf = new PerfSample { FpsAvg = 72, Lines = 3 } });
                var back = BuildHistory.Load(id);
                Assert.AreEqual(1, back.Count);
                Assert.AreEqual("0.1.0", back[0].Version);
                Assert.AreEqual(72, back[0].Perf.FpsAvg);
            }
            finally
            {
                if (System.IO.Directory.Exists(dir))
                    System.IO.Directory.Delete(dir, true);
            }
        }

        [Test]
        public void SceneCheckUsesSceneRefBeforePath()
        {
            Assert.AreEqual(CheckLevel.Ok, BuildChecks.SceneCheck("Assets/A.unity", "Assets/A.unity").Level);
            Assert.AreEqual(CheckLevel.Ok, BuildChecks.SceneCheck(null, "Assets/A.unity").Level);
            var mismatch = BuildChecks.SceneCheck("Assets/Copy.unity", "Assets/Real.unity");
            Assert.AreEqual(CheckLevel.Block, mismatch.Level, "the Experis trap of 2026-10-28");
            StringAssert.Contains("Assets/Copy.unity", mismatch.Detail);
            Assert.AreEqual(CheckLevel.Block, BuildChecks.SceneCheck(null, null).Level);
        }
    }
}
