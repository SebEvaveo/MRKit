using NUnit.Framework;

namespace Evaveo.MRKit.Platform.Pico.Tests
{
    public class PlatformPicoModuleTests
    {
        [Test]
        public void Config_CreatesModule_WithMatchingId()
        {
            var config = new PlatformPicoConfig();
            Assert.AreEqual(config.ModuleId, config.CreateModule().Id);
        }
    }
}
