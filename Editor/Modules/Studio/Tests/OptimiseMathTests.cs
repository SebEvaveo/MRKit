using NUnit.Framework;

namespace Evaveo.MRKit.Editor.Tests
{
    public sealed class OptimiseMathTests
    {
        [Test]
        public void LevelThresholds()
        {
            Assert.AreEqual(BudgetLevel.Green, OptimiseMath.Level(79, 100));
            Assert.AreEqual(BudgetLevel.Orange, OptimiseMath.Level(81, 100));
            Assert.AreEqual(BudgetLevel.Orange, OptimiseMath.Level(100, 100));
            Assert.AreEqual(BudgetLevel.Red, OptimiseMath.Level(101, 100));
        }

        [Test]
        public void TextureMBCapsAndMips()
        {
            var expected = 256.0 * 256 * 128 / 36 / 8 / 1048576 * 4 / 3;
            Assert.AreEqual(expected, OptimiseMath.TextureMB(4096, 4096, 256, true), 1e-9, "4096² capped at 256");
            Assert.AreEqual(expected * 3 / 4, OptimiseMath.TextureMB(256, 256, 2048, false), 1e-9, "no mips, not capped");
            Assert.AreEqual(OptimiseMath.TextureMB(512, 256, 0, false), OptimiseMath.TextureMB(1024, 512, 512, false), 1e-9, "aspect kept");
        }

        [Test]
        public void ShaderVariantLogIgnoresUnity2022Blocks()
        {
            // Excerpts of the shared Editor.log of 2026-11-02: a Unity 6 block (this project) and an Unity 2022 one.
            var lines = new[]
            {
                "Compiling shader \"Universal Render Pipeline/Lit\"",
                "  Pass \"ForwardLit\" (vp)",
                "    Target graphics API: vulkan",
                "  Pass ForwardLit (vp, vulkan) finished in 3301.60 seconds. Local cache hits 3904 (11.21s CPU time), remote cache hits 0 (0.00s CPU time), compiled 17600 variants (52794.84s CPU time), skipped 0 variants.",
                "Compiling shader \"Universal Render Pipeline/Lit\" pass \"ForwardLit\" (vp)",
                "    Full variant space:         12834570240",
                "    finished in 26.61 seconds. Local cache hits 36992 (409.84s CPU time), remote cache hits 0 (0.00s CPU time), compiled 0 variants (0.00s CPU time), skipped 0 variants",
            };
            var r = ShaderVariantLog.Parse(lines);
            Assert.AreEqual(1, r.Count);
            Assert.AreEqual("Universal Render Pipeline/Lit", r[0].shader);
            Assert.AreEqual(17600, r[0].compiled);
            Assert.AreEqual(3301.6, r[0].seconds, 1e-6);
        }
    }
}
