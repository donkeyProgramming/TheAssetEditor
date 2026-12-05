using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Shared.Core.Misc;
using Shared.Core.ToolCreation;

namespace Shared.Core.DependencyInjection
{
    public class DependencyContainer
    {
        public virtual void Register(IServiceCollection serviceCollection) { }

        public virtual void RegisterTools(IEditorDatabase factory) { }

        // Registers every concrete T in this container's assembly as itself
        protected void RegisterAllAsOriginalType<T>(IServiceCollection serviceCollection, ServiceLifetime lifetime)
        {
            foreach (var implementation in FindImplementations<T>())
                serviceCollection.Add(new ServiceDescriptor(implementation, implementation, lifetime));
        }

        // Registers every concrete T in this container's assembly as T
        protected void RegisterAllAsInterface<T>(IServiceCollection serviceCollection, ServiceLifetime lifetime)
        {
            foreach (var implementation in FindImplementations<T>())
                serviceCollection.Add(new ServiceDescriptor(typeof(T), implementation, lifetime));
        }

        // The derived container's own assembly, rather than Assembly.GetCallingAssembly(), which depends on
        // how the call got here (a base class in another assembly, or JIT inlining, changes the answer)
        List<Type> FindImplementations<T>() => GetType().Assembly
            .GetTypes()
            .Where(type => typeof(T).IsAssignableFrom(type))
            .Where(type => !type.IsAbstract)
            .ToList();

        protected void RegisterGameComponent<T>(IServiceCollection serviceCollection) where T : class, IGameComponent
        {
            serviceCollection.AddScoped<T>();
            serviceCollection.AddScoped<IGameComponent, T>(x => x.GetRequiredService<T>());
        }

        protected void RegisterGameComponent<TInterface, TActual>(IServiceCollection serviceCollection) where TInterface : class, IGameComponent where TActual : class, TInterface
        {
            serviceCollection.AddScoped<TInterface, TActual>();
            serviceCollection.AddScoped<IGameComponent, TInterface>(x => x.GetRequiredService<TInterface>());
        }

        // A component only TEditor's 3D view gets. It's keyed by the editor's type, which ScopeRepository
        // hands to IScopeOwnerAware services, so other editors' scopes never build it.
        protected void RegisterEditorGameComponent<TEditor, TComponent>(IServiceCollection serviceCollection) where TEditor : IEditorInterface where TComponent : class, IGameComponent
        {
            serviceCollection.AddScoped<TComponent>();
            serviceCollection.AddKeyedScoped<IGameComponent>(typeof(TEditor), (x, _) => x.GetRequiredService<TComponent>());
        }

        protected void RegisterWindow<TForm>(IServiceCollection serviceCollection) where TForm : Window
        {
            serviceCollection.AddTransient<TForm>();
            serviceCollection.AddScoped<Func<TForm>>(x => () => x.GetRequiredService<TForm>());
            serviceCollection.AddScoped<IAbstractFormFactory<TForm>, AbstractFormFactory<TForm>>();
        }
    }
}
