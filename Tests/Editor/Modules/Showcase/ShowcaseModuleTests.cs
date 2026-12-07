using NUnit.Framework;

namespace Evaveo.MRKit.Showcase.Tests
{
    public class ShowcaseModuleTests
    {
        [Test]
        public void Config_CreatesModule_WithMatchingId()
        {
            var config = new ShowcaseConfig();
            Assert.AreEqual(config.ModuleId, config.CreateModule().Id);
        }
    }
}
