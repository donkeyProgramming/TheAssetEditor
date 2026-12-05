using System;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Shared.Core.ToolCreation;

namespace GameWorld.Core.Components
{
    public interface IComponentInserter
    {
        void Execute();
    }

    // Adds the shared components, plus those registered for the editor that owns the scope
    // (DependencyContainer.RegisterEditorGameComponent). Every scope builds this to tell it its owner,
    // so it resolves the game and the components only when an editor calls Execute.
    public class ComponentInserter : IComponentInserter, IScopeOwnerAware
    {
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
            foreach (var component in _serviceProvider.GetServices<IGameComponent>())
                wpfGame.AddComponent(component);

            if (_scopeOwner == null)
                return;
            foreach (var component in _serviceProvider.GetKeyedServices<IGameComponent>(_scopeOwner))
                wpfGame.AddComponent(component);
        }
    }
}
