using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Core.Tests
{
    public class XpDefinitionTests
    {
        static ExperienceDefinition Make(string id, bool board)
        {
            var d = ScriptableObject.CreateInstance<ExperienceDefinition>();
            d.SetForTest(id, board ? new GameObject("Board") : null);
            return d;
        }

        [Test]
        public void ValidateRejectsEmptyIdAndMissingBoard()
        {
            var d = Make("", true);
            Assert.IsFalse(d.Validate(out var e1)); StringAssert.Contains("Id", e1);
            d = Make("Experis", false);
            Assert.IsFalse(d.Validate(out var e2)); StringAssert.Contains("Board", e2);
            d = Make("Experis", true);
            Assert.IsTrue(d.Validate(out _));
        }
    }
}
