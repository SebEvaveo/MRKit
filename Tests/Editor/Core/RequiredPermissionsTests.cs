using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Core.Tests
{
    public class RequiredPermissionsTests
    {
        [Test]
        public void RequiredPermissions_IgnoresDuplicates()
        {
            var p = new RequiredPermissions();
            p.Add("a.b.C");
            p.Add("a.b.C");
            p.Add("x.Y");
            p.Add("");
            p.Add(null);
            Assert.AreEqual(new[] { "a.b.C", "x.Y" }, p.All);
        }
    }
}
