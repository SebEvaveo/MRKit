using System;
using Evaveo.MRKit.Core.Modules;
using NUnit.Framework;

namespace Evaveo.MRKit.Core.Tests
{
    public class MRContextTests
    {
        interface IFoo { }
        sealed class Foo : IFoo { }
        sealed class Bar { }

        [Test]
        public void Register_Then_TryGet_ReturnsService()
        {
            var ctx = new MRContext();
            var foo = new Foo();
            ctx.Register<IFoo>(foo);
            Assert.IsTrue(ctx.TryGet<IFoo>(out var found));
            Assert.AreSame(foo, found);
            Assert.AreSame(foo, ctx.Get<IFoo>());
        }

        [Test]
        public void TryGet_Missing_ReturnsFalse_AndNull()
        {
            var ctx = new MRContext();
            Assert.IsFalse(ctx.TryGet<Bar>(out var found));
            Assert.IsNull(found);
        }

        [Test]
        public void Register_Twice_Throws_WithTypeName()
        {
            var ctx = new MRContext();
            ctx.Register(new Bar());
            var ex = Assert.Throws<InvalidOperationException>(() => ctx.Register(new Bar()));
            StringAssert.Contains(nameof(Bar), ex.Message);
        }

        [Test]
        public void Get_Missing_Throws_WithTypeName()
        {
            var ctx = new MRContext();
            var ex = Assert.Throws<InvalidOperationException>(() => ctx.Get<Bar>());
            StringAssert.Contains(nameof(Bar), ex.Message);
            StringAssert.Contains("aucun module ne l'a enregistré", ex.Message);
        }

        [Test]
        public void Register_Null_Throws()
        {
            var ctx = new MRContext();
            Assert.Throws<ArgumentNullException>(() => ctx.Register<Bar>(null));
        }

        [Test]
        public void Register_ByConcreteType_IsNotFoundByInterface()
        {
            var ctx = new MRContext();
            ctx.Register(new Foo());
            Assert.IsFalse(ctx.TryGet<IFoo>(out _));
        }
    }
}
