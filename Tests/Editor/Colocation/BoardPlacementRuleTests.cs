using NUnit.Framework;

namespace Evaveo.MRKit.Colocation.Tests
{
    /// <summary>Quel placement tient le plateau (local de TablePlacement ou partagé) et s'il est montré.</summary>
    public class BoardPlacementRuleTests
    {
        [Test]
        public void Participant_NotResolved_NotSolo_SharedAndHidden()
        {
            var choice = BoardPlacementRule.Decide(host: false, unaligned: false, sharedResolved: false);
            Assert.AreEqual(BoardPlacement.Shared, choice.Placement);
            Assert.IsFalse(choice.Visible, "jamais de plateau partagé deviné");
        }

        [Test]
        public void Participant_Solo_LocalAndShown()
        {
            var choice = BoardPlacementRule.Decide(host: false, unaligned: true, sharedResolved: false);
            Assert.AreEqual(BoardPlacement.Local, choice.Placement);
            Assert.IsTrue(choice.Visible, "continuer seul : son plateau, sur sa table ou devant");
        }

        [Test]
        public void Participant_SoloThenHostTableFound_SharedAndShown()
        {
            var choice = BoardPlacementRule.Decide(host: false, unaligned: true, sharedResolved: true);
            Assert.AreEqual(BoardPlacement.Shared, choice.Placement);
            Assert.IsTrue(choice.Visible);
        }

        [Test]
        public void Participant_Resolved_SharedAndShown()
        {
            var choice = BoardPlacementRule.Decide(host: false, unaligned: false, sharedResolved: true);
            Assert.AreEqual(BoardPlacement.Shared, choice.Placement);
            Assert.IsTrue(choice.Visible);
        }

        [Test]
        public void Host_NotPlacedYet_LocalAndShown()
        {
            var choice = BoardPlacementRule.Decide(host: true, unaligned: false, sharedResolved: false);
            Assert.AreEqual(BoardPlacement.Local, choice.Placement);
            Assert.IsTrue(choice.Visible);
        }

        [Test]
        public void Host_Placed_SharedAndShown()
        {
            var choice = BoardPlacementRule.Decide(host: true, unaligned: false, sharedResolved: true);
            Assert.AreEqual(BoardPlacement.Shared, choice.Placement);
            Assert.IsTrue(choice.Visible);
        }
    }
}
