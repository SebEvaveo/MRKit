using NUnit.Framework;

namespace Evaveo.MRKit.Media.Tests
{
    public sealed class NarrationMixTests
    {
        [Test]
        public void VideoLoopsWhileTheVoiceIsNotOver()
        {
            Assert.IsTrue(NarrationMix.LoopVideo(narrationPending: true));
            Assert.IsFalse(NarrationMix.LoopVideo(narrationPending: false));
        }

        [Test]
        public void VideoStaysInTheBackgroundWheneverThereIsAVoice()
        {
            Assert.AreEqual(0.2f, NarrationMix.VideoVolume(0.8f, true, 0.25f), 1e-5f);
            Assert.AreEqual(0.8f, NarrationMix.VideoVolume(0.8f, false, 0.25f), 1e-5f);
            Assert.AreEqual(0.8f, NarrationMix.VideoVolume(0.8f, true, 3f), 1e-5f);
        }

        [Test]
        public void LateHeadset_VideoLoopsUnderTheVoice()
        {
            // 8 s part (10 to 18 s in the file) under a 25 s voice.
            var p = NarrationMix.At(12, 25f, 10, 18);
            Assert.AreEqual(12f, p.NarrationTime, 1e-4f);
            Assert.IsFalse(p.NarrationOver);
            Assert.AreEqual(14, p.VideoTime, 1e-6);   // Second loop, 4 s in.
            Assert.IsTrue(p.VideoPlaying);
        }

        [Test]
        public void LateHeadset_VoiceOver_VideoEndsItsLastLoop()
        {
            var p = NarrationMix.At(26, 25f, 10, 18);    // Voice over at 25 s, the 4th loop runs until 32 s.
            Assert.IsTrue(p.NarrationOver);
            Assert.AreEqual(25f, p.NarrationTime, 1e-4f);
            Assert.AreEqual(12, p.VideoTime, 1e-6);
            Assert.IsTrue(p.VideoPlaying);

            p = NarrationMix.At(33, 25f, 10, 18);
            Assert.IsFalse(p.VideoPlaying);
            Assert.AreEqual(10, p.VideoTime, 1e-6);    // Back at its start, ready to play again.
        }

        [Test]
        public void LateHeadset_NoVoice_OrUnknownEnd()
        {
            var p = NarrationMix.At(5, 0f, 10, 18);
            Assert.AreEqual(15, p.VideoTime, 1e-6);
            Assert.IsTrue(p.VideoPlaying);
            Assert.IsFalse(NarrationMix.At(9, 0f, 10, 18).VideoPlaying);

            p = NarrationMix.At(40, 25f, 10, 0);        // Video not prepared: its end is unknown.
            Assert.AreEqual(50, p.VideoTime, 1e-6);
            Assert.IsTrue(p.VideoPlaying);
            Assert.AreEqual(0, NarrationMix.At(-3, 25f, 10, 18).NarrationTime, 1e-6);
        }

        [Test]
        public void StoryCardBodyJoinsMessageAndDetail()
        {
            Assert.AreEqual("A\n\nB", new StoryCard { Message = "A", Detail = "B" }.Body);
            Assert.AreEqual("A", new StoryCard { Message = "A" }.Body);
            Assert.IsTrue(new StoryCard().IsEmpty);
            Assert.IsFalse(new StoryCard().HasVideo);
        }
    }
}
