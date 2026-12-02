using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Evaveo.MRKit.Editor
{
    public enum BudgetLevel { Green, Orange, Red }

    /// <summary>Pure estimations of the Optimisation tab.</summary>
    public static class OptimiseMath
    {
        /// <summary>Green up to 80 % of the budget, orange up to 100 %, red beyond.</summary>
        public static BudgetLevel Level(double value, double budget)
        {
            if (budget <= 0)
                return BudgetLevel.Green;
            var ratio = value / budget;
            return ratio > 1.0 ? BudgetLevel.Red : ratio > 0.8 ? BudgetLevel.Orange : BudgetLevel.Green;
        }

        /// <summary>
        /// GPU memory of a texture on Android, in MB (estimate): ASTC 6×6 (128 bits per 36 pixels), capped at
        /// <paramref name="maxSize"/> keeping the aspect, mip chain = × 4/3.
        /// </summary>
        public static double TextureMB(int width, int height, int maxSize, bool mips)
        {
            if (width <= 0 || height <= 0)
                return 0;
            var longest = Math.Max(width, height);
            double w = width, h = height;
            if (maxSize > 0 && longest > maxSize)
            {
                var f = (double)maxSize / longest;
                w *= f;
                h *= f;
            }
            return w * h * 128.0 / 36.0 / 8.0 * (mips ? 4.0 / 3.0 : 1.0) / 1048576.0;
        }
    }

    /// <summary>
    /// Shader variants compiled at the last build, read in <c>Editor.log</c>. The log is shared with any other Unity
    /// Editor running (an Unity 2022 project on 2026-11-02): only Unity 6 blocks are kept — a « Compiling shader »
    /// header followed by « Pass … (vp, vulkan) finished in … compiled N variants ».
    /// </summary>
    public static class ShaderVariantLog
    {
        static readonly Regex k_Header = new(@"^Compiling shader ""(?<shader>[^""]+)""\s*$");
        static readonly Regex k_Pass = new(@"^\s+Pass (?<pass>.*?) \(vp, \w+\) finished in (?<sec>[\d.]+) seconds\..*?compiled (?<n>\d+) variants");

        public static List<(string shader, string pass, int compiled, double seconds)> Parse(IEnumerable<string> lines)
        {
            var result = new List<(string, string, int, double)>();
            string shader = null;
            foreach (var line in lines)
            {
                var h = k_Header.Match(line);
                if (h.Success)
                {
                    shader = h.Groups["shader"].Value;
                    continue;
                }
                if (shader == null)
                    continue;
                var p = k_Pass.Match(line);
                if (!p.Success)
                    continue;
                var n = int.Parse(p.Groups["n"].Value, CultureInfo.InvariantCulture);
                if (n > 0)
                    result.Add((shader, p.Groups["pass"].Value.Trim(), n, double.Parse(p.Groups["sec"].Value, CultureInfo.InvariantCulture)));
            }
            return result;
        }
    }
}
