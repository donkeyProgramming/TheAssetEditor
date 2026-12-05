using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;

namespace Shared.CoreTest.DependencyInjection
{
    public class DependencyContainerTests
    {
        public interface IScopedThing { }
        public class ScopedThingA : IScopedThing { }
        public class ScopedThingB : IScopedThing { }
        public abstract class AbstractScopedThing : IScopedThing { }

        public interface ITransientThing { }
        public class TransientThing : ITransientThing { }

        class TestContainer : DependencyContainer
        {
            public override void ConfigureServices(IServiceCollection serviceCollection)
            {
                RegisterAllAsInterface<IScopedThing>(serviceCollection, ServiceLifetime.Scoped);
                RegisterAllAsOriginalType<IScopedThing>(serviceCollection, ServiceLifetime.Scoped);
                RegisterAllAsInterface<ITransientThing>(serviceCollection, ServiceLifetime.Transient);
                RegisterAllAsOriginalType<ITransientThing>(serviceCollection, ServiceLifetime.Transient);
            }
        }

        static ServiceCollection Register()
        {
            var services = new ServiceCollection();
            new TestContainer().ConfigureServices(services);
            return services;
        }

        [Test]
        public void RegisterAllAsInterface_registers_the_container_assemblys_types_with_the_lifetime_given()
        {
            var services = Register();

            var scoped = services.Where(x => x.ServiceType == typeof(IScopedThing)).ToList();
            Assert.That(scoped.Select(x => x.ImplementationType), Is.EquivalentTo(new[] { typeof(ScopedThingA), typeof(ScopedThingB) }));
            Assert.That(scoped.Select(x => x.Lifetime), Is.All.EqualTo(ServiceLifetime.Scoped));

            var transient = services.Single(x => x.ServiceType == typeof(ITransientThing));
            Assert.That(transient.ImplementationType, Is.EqualTo(typeof(TransientThing)));
            Assert.That(transient.Lifetime, Is.EqualTo(ServiceLifetime.Transient));
        }

        [Test]
        public void RegisterAllAsOriginalType_registers_the_container_assemblys_types_with_the_lifetime_given()
        {
            var services = Register();

            var scoped = services.Where(x => x.ServiceType == typeof(ScopedThingA) || x.ServiceType == typeof(ScopedThingB)).ToList();
            Assert.That(scoped.Select(x => x.ImplementationType), Is.EquivalentTo(new[] { typeof(ScopedThingA), typeof(ScopedThingB) }));
            Assert.That(scoped.Select(x => x.Lifetime), Is.All.EqualTo(ServiceLifetime.Scoped));

            var transient = services.Single(x => x.ServiceType == typeof(TransientThing));
            Assert.That(transient.Lifetime, Is.EqualTo(ServiceLifetime.Transient));
        }

        [Test]
        public void A_scoped_type_is_one_instance_per_scope()
        {
            using var provider = Register().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            using var scopeA = provider.CreateScope();
            using var scopeB = provider.CreateScope();

            var first = scopeA.ServiceProvider.GetRequiredService<ScopedThingA>();
            Assert.That(scopeA.ServiceProvider.GetRequiredService<ScopedThingA>(), Is.SameAs(first));
            Assert.That(scopeB.ServiceProvider.GetRequiredService<ScopedThingA>(), Is.Not.SameAs(first));
            Assert.That(scopeA.ServiceProvider.GetRequiredService<TransientThing>(), Is.Not.SameAs(scopeA.ServiceProvider.GetRequiredService<TransientThing>()));
        }
    }
}
