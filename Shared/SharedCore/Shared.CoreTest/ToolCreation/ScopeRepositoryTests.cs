using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.ToolCreation
{
    public class ScopeRepositoryTests
    {
        class Resource : IDisposable
        {
            public bool IsDisposed { get; private set; }
            public void Dispose() => IsDisposed = true;
        }

        class BrokenEditor : IEditorInterface
        {
            public static Resource? Resource { get; private set; }

            public BrokenEditor(Resource resource)
            {
                Resource = resource;
                throw new InvalidOperationException("Broken");
            }

            public string DisplayName { get; set; } = "Broken";
            public void Close() { }
        }

        [Test]
        public void AnEditorThatFailsToConstruct_DisposesWhatItsScopeCreated()
        {
            var services = new ServiceCollection();
            services.AddScoped<ScopeToken>();
            services.AddScoped<Resource>();
            services.AddScoped<BrokenEditor>();
            using var provider = services.BuildServiceProvider();
            using var scopes = new ScopeRepository(provider);

            Assert.That(() => scopes.CreateScope(typeof(BrokenEditor)), Throws.InvalidOperationException.With.Message.EqualTo("Broken"));

            Assert.That(BrokenEditor.Resource!.IsDisposed, Is.True);
            Assert.That(scopes.GetEditorHandles(), Is.Empty);
        }
    }
}
