using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Editor
{
    /// <summary>Performance read on the headset (<c>XpBuild.Measure</c>), kept with the build it measured.</summary>
    [Serializable]
    public sealed class PerfSample
    {
        public double FpsAvg;
        public double FpsMin;
        public double GpuPct;
        public double CpuPct;
        public int Stale;
        /// <summary>Performance lines read; 0 = nothing measured.</summary>
        public int Lines;
        public string Date;

        static readonly Regex k_Fps = new(@"FPS=(\d+)/\d+");
        static readonly Regex k_Stale = new(@"Stale=(\d+)");
        static readonly Regex k_Gpu = new(@"GPU%=([\d.]+)");
        static readonly Regex k_Cpu = new(@"CPU%=([\d.]+)");

        /// <summary>Averages the once-per-second VrApi lines of logcat (<c>FPS=89/90,…,Stale=0,…,GPU%=0.56,CPU%=0.56…</c>).</summary>
        public static PerfSample Parse(IEnumerable<string> lines)
        {
            var s = new PerfSample { FpsMin = double.MaxValue, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            foreach (var line in lines)
            {
                var fps = k_Fps.Match(line);
                if (!fps.Success)
                    continue;
                var f = double.Parse(fps.Groups[1].Value, CultureInfo.InvariantCulture);
                s.Lines++;
                s.FpsAvg += f;
                s.FpsMin = Math.Min(s.FpsMin, f);
                s.Stale += (int)Num(k_Stale, line);
                s.GpuPct += Num(k_Gpu, line) * 100;
                s.CpuPct += Num(k_Cpu, line) * 100;
            }
            if (s.Lines == 0)
                return new PerfSample { Date = s.Date };
            s.FpsAvg /= s.Lines;
            s.GpuPct /= s.Lines;
            s.CpuPct /= s.Lines;
            return s;
        }

        static double Num(Regex r, string line)
        {
            var m = r.Match(line);
            return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }
    }

    /// <summary>One build of an XP, as listed in the Build tab's history.</summary>
    [Serializable]
    public sealed class BuildRecord
    {
        public string Date;
        public string Version;
        public int Code;
        public double Seconds;
        public long ApkBytes;
        public bool Success;
        public bool ScriptsOnly;
        public bool FastIl2cpp;
        public bool Development;
        /// <summary>Full-VR build (VRShell + XP scene), else mixed reality.</summary>
        public bool Vr;
        public string Message;
        public PerfSample Perf;

        /// <summary>
        /// A scripts-only build reuses the last full build's player: allowed only after a successful build with the
        /// same IL2CPP, development and MR / VR settings (the VR build has one more scene).
        /// </summary>
        public static bool ScriptsOnlyAllowed(IReadOnlyList<BuildRecord> history, bool fastIl2cpp, bool development, bool vr = false)
        {
            for (var i = (history?.Count ?? 0) - 1; i >= 0; i--)
            {
                var r = history[i];
                if (!r.Success)
                    continue;
                return r.FastIl2cpp == fastIl2cpp && r.Development == development && r.Vr == vr;
            }
            return false;
        }
    }

    /// <summary>Build history of each XP, local to this machine: <c>Builds/&lt;Id&gt;/history.json</c>.</summary>
    public static class BuildHistory
    {
        [Serializable]
        sealed class File_
        {
            public List<BuildRecord> Builds = new();
        }

        public static string PathOf(string id) => Path.Combine(XpBuild.BuildsFolder, id, "history.json").Replace('\\', '/');

        public static List<BuildRecord> Load(string id)
        {
            var path = PathOf(id);
            return File.Exists(path) ? JsonUtility.FromJson<File_>(File.ReadAllText(path))?.Builds ?? new List<BuildRecord>()
                                     : new List<BuildRecord>();
        }

        public static void Append(string id, BuildRecord record)
        {
            var list = Load(id);
            list.Add(record);
            Save(id, list);
        }

        public static void Save(string id, List<BuildRecord> list)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathOf(id))!);
            File.WriteAllText(PathOf(id), JsonUtility.ToJson(new File_ { Builds = list }, true));
        }
    }

    /// <summary>Quick build options of this machine (Build tab), applied to the player settings only during a build.</summary>
    public static class XpBuildOptions
    {
        const string k_ScriptsOnly = "GodMode.Build.ScriptsOnly";
        const string k_FastIl2cpp = "GodMode.Build.FastIl2cpp";
        const string k_Vr = "GodMode.Build.Vr";

        /// <summary>Mode de build choisi dans l'onglet Build : VR complète (APK « -VR ») au lieu de réalité mixte.</summary>
        public static bool Vr
        {
            get => EditorPrefs.GetBool(k_Vr, false);
            set => EditorPrefs.SetBool(k_Vr, value);
        }

        public static bool ScriptsOnly
        {
            get => EditorPrefs.GetBool(k_ScriptsOnly, false);
            set => EditorPrefs.SetBool(k_ScriptsOnly, value);
        }

        /// <summary>IL2CPP « Faster (smaller) builds » for test builds, instead of « Faster runtime ».</summary>
        public static bool FastIl2cpp
        {
            get => EditorPrefs.GetBool(k_FastIl2cpp, false);
            set => EditorPrefs.SetBool(k_FastIl2cpp, value);
        }
    }
}
