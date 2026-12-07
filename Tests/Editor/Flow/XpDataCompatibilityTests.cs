using System.Collections.Generic;
using NUnit.Framework;

namespace Evaveo.MRKit.Flow.Tests
{
    public class XpDataCompatibilityTests
    {
        static readonly string[] k_Apk =
        {
            "Gm.Board, Gm.Kit|m_Size:System.Single;m_Theme:UnityEngine.UIElements.ThemeStyleSheet;m_New:System.Int32",
            "Gm.Empty, Gm.Kit|",
        };

        static XpDataEntry Entry(params string[] layout) =>
            new() { id = "Xp", stamp = "old", layout = new List<string>(layout) };

        [Test]
        public void NewerApkWithAddedFieldsStaysCompatible()
        {
            var apk = XpData.ParseLayouts(k_Apk);
            var e = Entry("Gm.Board, Gm.Kit|m_Size:System.Single", "Gm.Empty, Gm.Kit|");
            Assert.IsTrue(XpData.IsCompatible(e, new Dictionary<string, string> { ["Xp"] = "new" }, apk));
        }

        [Test]
        public void MissingTypeOrFieldOrChangedTypeIsIncompatible()
        {
            var apk = XpData.ParseLayouts(k_Apk);
            Assert.AreEqual(new[] { "type Gone" }, XpData.Missing(Entry("Gm.Gone, Gm.Kit|"), apk).ToArray());
            Assert.AreEqual(new[] { "Board.m_Old" }, XpData.Missing(Entry("Gm.Board, Gm.Kit|m_Old:System.Single"), apk).ToArray());
            Assert.AreEqual(1, XpData.Missing(Entry("Gm.Board, Gm.Kit|m_Size:System.Int32"), apk).Count);
            Assert.IsFalse(XpData.IsCompatible(Entry("Gm.Gone, Gm.Kit|"), null, apk));
        }

        [Test]
        public void OldPublicationWithoutLayoutUsesStamp()
        {
            var apk = XpData.ParseLayouts(k_Apk);
            var e = new XpDataEntry { id = "Xp", stamp = "abc" };
            Assert.IsTrue(XpData.IsCompatible(e, new Dictionary<string, string> { ["Xp"] = "abc" }, apk));
            Assert.IsFalse(XpData.IsCompatible(e, new Dictionary<string, string> { ["Xp"] = "def" }, apk));
        }
    }
}
