using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Core.Tests
{
    public class TextSourcesTests
    {
        [Test]
        public void RawTextSource_Get_ReturnsFallback()
        {
            var raw = new RawTextSource();
            Assert.AreEqual("Bonjour", raw.Get("Kit", "kit.hello", "Bonjour"));
            Assert.IsFalse(raw.IsRtl);
            Assert.AreEqual("abc", raw.ForTmp("abc"));
        }

        [Test]
        public void TextSources_DefaultIsRaw_AndSettingRaisesChanged()
        {
            var saved = TextSources.Current;
            try
            {
                TextSources.Current = null;
                Assert.IsInstanceOf<RawTextSource>(TextSources.Current);
                var raised = 0;
                void OnChanged() => raised++;
                TextSources.Changed += OnChanged;
                TextSources.Current = new RawTextSource();
                TextSources.Changed -= OnChanged;
                Assert.AreEqual(1, raised);
            }
            finally { TextSources.Current = saved; }
        }
    }
}
