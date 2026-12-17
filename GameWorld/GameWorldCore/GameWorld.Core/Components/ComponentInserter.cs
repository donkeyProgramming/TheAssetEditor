using System;
using System.Collections.Generic;
using System.Linq;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Serilog;
using Shared.Core.Misc;
using Shared.Core.ToolCreation;

namespace GameWorld.Core.Components
{
    public interface IComponentInserter
    {
        void Execute();
    }

    /// <summary>The registrations of 3D components, kept so they can be made one at a time when making them all at once
    /// fails: a plugin's component that can't be made mustn't stop every 3D editor opening.</summary>
    public sealed class GameComponentRegistrations(IServiceCollection services)
    {
        public IReadOnlyList<ServiceDescriptor> Get(object? key) => services
            .Where(x => x.ServiceType == typeof(IGameComponent) && x.IsKeyedService == (key != null) && (key == null || Equals(x.ServiceKey, key)))
            .ToList();
    }

    // Adds the shared components, plus those registered for the editor that owns the scope
    // (EditorInfoBuilder.AddGameComponent). Every scope builds this to tell it its owner,
    // so it resolves the game and the components only when an editor calls Execute.
    public class ComponentInserter : IComponentInserter, IScopeOwnerAware
    {
        static readonly ILogger s_logger = Logging.Create<ComponentInserter>();

        private readonly IServiceProvider _serviceProvider;
        private Type? _scopeOwner;

        public ComponentInserter(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public void SetScopeOwner(Type ownerType) => _scopeOwner = ownerType;

        public void Execute()
        {
            var wpfGame = _serviceProvider.GetRequiredService<IWpfGame>();
            wpfGame.ForceEnsureCreated();
            foreach (var component in Create(null, () => _serviceProvider.GetServices<IGameComponent>()))
                wpfGame.AddComponent(component);

            if (_scopeOwner == null)
                return;
            foreach (var component in Create(_scopeOwner, () => _serviceProvider.GetKeyedServices<IGameComponent>(_scopeOwner)))
                wpfGame.AddComponent(component);
        }

        // All at once, as usual. If one of them can't be made, each on its own, leaving out those that fail.
        IEnumerable<IGameComponent> Create(object? key, Func<IEnumerable<IGameComponent?>> createAll)
        {
            try
            {
                return createAll().OfType<IGameComponent>().ToList();
            }
            catch (Exception e)
            {
                s_logger.Error(e, "A 3D component couldn't be made. Making them one at a time, without those that fail");
            }

            var components = new List<IGameComponent>();
            foreach (var registration in _serviceProvider.GetRequiredService<GameComponentRegistrations>().Get(key))
            {
                try
                {
                    if (CreateOne(registration, key) is IGameComponent component)
                        components.Add(component);
                }
                catch (Exception e)
                {
                    var type = registration.IsKeyedService ? registration.KeyedImplementationType : registration.ImplementationType;
                    s_logger.Error(e, "Left out the 3D component {Component}, which couldn't be made", type?.FullName ?? "registered by a factory");
                }
            }
            return components;
        }

        object? CreateOne(ServiceDescriptor registration, object? key)
        {
            if (registration.IsKeyedService)
            {
                return registration.KeyedImplementationInstance
                    ?? registration.KeyedImplementationFactory?.Invoke(_serviceProvider, key)
                    ?? ActivatorUtilities.CreateInstance(_serviceProvider, registration.KeyedImplementationType!);
            }

            return registration.ImplementationInstance
                ?? registration.ImplementationFactory?.Invoke(_serviceProvider)
                ?? ActivatorUtilities.CreateInstance(_serviceProvider, registration.ImplementationType!);
        }
    }
}
