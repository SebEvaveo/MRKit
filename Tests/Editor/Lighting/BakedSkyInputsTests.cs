using System.Text;
using Evaveo.MRKit.Lighting.Editor;
using NUnit.Framework;
using Entry = Evaveo.MRKit.Lighting.Editor.BakedSkyInputs.Entry;

namespace Evaveo.MRKit.Lighting.Tests
{
    public sealed class BakedSkyInputsTests
    {
        static readonly Entry[] Baked =
        {
            new("scene", "SkyBake.unity", "s1"),
            new("mat:_PaperColor", "M_SkyDome.mat (_PaperColor)", "1 1 1 1"),
            new("shader", "DA_Aquarelle.shader", "v1", true),
        };

        [Test]
        public void SameInputsAreUpToDate()
        {
            var (blocking, warnings) = BakedSkyInputs.Compare(Baked, Baked);
            Assert.IsEmpty(blocking);
            Assert.IsEmpty(warnings);
        }

        [Test]
        public void ShaderEvolutionWarnsWithoutBlocking()
        {
            var now = new[] { Baked[0], Baked[1], new Entry("mat:_Reveal", "M_SkyDome.mat (_Reveal)", "1"), new Entry("shader", "DA_Aquarelle.shader", "v2", true) };
            var (blocking, warnings) = BakedSkyInputs.Compare(Baked, now);
            Assert.IsEmpty(blocking, "a shader change, or a property it adds, must never block a build");
            CollectionAssert.AreEqual(new[] { "DA_Aquarelle.shader" }, warnings);
        }

        [Test]
        public void ShaderDefaultMovingWarnsButAValueSetOnTheMaterialBlocks()
        {
            var baked = new[] { new Entry("mat:_Reveal", "_Reveal", "1", true) };
            Assert.IsEmpty(BakedSkyInputs.Compare(baked, new[] { new Entry("mat:_Reveal", "_Reveal", "0.5", true) }).blocking);
            CollectionAssert.AreEqual(new[] { "_Reveal" }, BakedSkyInputs.Compare(baked, new[] { new Entry("mat:_Reveal", "_Reveal", "0.5") }).blocking);
        }

        [Test]
        public void ShaderDroppingAPropertyDoesNotBlock()
        {
            Assert.IsEmpty(BakedSkyInputs.Compare(Baked, new[] { Baked[0], Baked[2] }).blocking);
        }

        [Test]
        public void RepaintedDomeBlocksAndIsNamed()
        {
            var now = new[] { Baked[0], new Entry("mat:_PaperColor", "M_SkyDome.mat (_PaperColor)", "0 0 0 1"), Baked[2] };
            CollectionAssert.AreEqual(new[] { "M_SkyDome.mat (_PaperColor)" }, BakedSkyInputs.Compare(Baked, now).blocking);
        }

        [Test]
        public void ContentHashIgnoresLineEndingsOfTextOnly()
        {
            Assert.AreEqual(Hash("a\nb\n"), Hash("a\r\nb\r\n"));
            Assert.AreNotEqual(Hash("a\nb\n"), Hash("a\nc\n"));
            Assert.AreNotEqual(Hash("\0a\n"), Hash("\0a\r\n"), "binary content is hashed as is");
        }

        static string Hash(string text) => BakedSkyInputs.ContentHash(Encoding.UTF8.GetBytes(text));
    }
}
