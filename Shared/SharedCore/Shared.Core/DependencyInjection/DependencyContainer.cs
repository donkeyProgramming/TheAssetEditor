using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Misc;

namespace Shared.Core.DependencyInjection
{
    public class DependencyContainer
    {
        public virtual void ConfigureServices(IServiceCollection serviceCollection) { }

        /// <summary>The service types this layer asks for as a list, so plugins are expected to add their own. A plugin
        /// that registers any other service the program provides gets a warning that it replaces it.</summary>
        public virtual IReadOnlyList<Type> ExtensionPoints => [];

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

        protected void RegisterWindow<TForm>(IServiceCollection serviceCollection) where TForm : Window
        {
            serviceCollection.AddTransient<TForm>();
            serviceCollection.AddScoped<Func<TForm>>(x => () => x.GetRequiredService<TForm>());
            serviceCollection.AddScoped<IAbstractFormFactory<TForm>, AbstractFormFactory<TForm>>();
        }
    }
}
