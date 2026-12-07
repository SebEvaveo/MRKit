using NUnit.Framework;

namespace Evaveo.MRKit.Diorama.Tests
{
    public class DioramaModuleTests
    {
        [Test]
        public void Config_CreatesModule_WithMatchingId()
        {
            var config = new DioramaConfig();
            Assert.AreEqual(config.ModuleId, config.CreateModule().Id);
        }
    }
}
