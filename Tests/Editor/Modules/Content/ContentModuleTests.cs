using NUnit.Framework;

namespace Evaveo.MRKit.Content.Tests
{
    public class ContentModuleTests
    {
        [Test]
        public void Config_CreatesModule_WithMatchingId()
        {
            var config = new ContentConfig();
            Assert.AreEqual(config.ModuleId, config.CreateModule().Id);
        }
    }
}
