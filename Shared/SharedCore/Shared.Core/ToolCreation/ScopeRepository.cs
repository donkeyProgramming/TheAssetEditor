using System.Collections;
using System.Reflection;
using System.Text;
using CommunityToolkit.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;

namespace Shared.Core.ToolCreation
{
    public interface IScopeRepository
    {
        List<IEditorInterface> GetEditorHandles();
        IServiceScope CreateScope(IEditorInterface owner);
        IEditorInterface CreateScope(Type owner);
        void RemoveScope(IEditorInterface owner);

        /// <summary>The scope of everything that isn't part of an editor, such as the main window. It lives as long as
        /// the application.</summary>
        IServiceProvider MainScope { get; }

        /// <summary>Resolves from <see cref="MainScope"/></summary>
        T GetRequiredServiceRootScope<T>() where T : notnull;
        T GetRequiredService<T>(IEditorInterface editorHandle) where T : notnull;

        void Print();
        IEditorInterface? GetEditorFromToken(ScopeToken token);
    }

    public class ScopeRepository : IScopeRepository, IDisposable
    {
        private record ScopeInfo(IServiceScope Scope, ScopeToken token);
        private readonly ILogger _logger = Logging.Create<ScopeRepository>();

        private readonly Dictionary<IEditorInterface, ScopeInfo> _scopes = [];
        private readonly IServiceProvider _rootProvider;
        private readonly IServiceScope _mainScope;

        public IServiceProvider MainScope => _mainScope.ServiceProvider;

        public List<IEditorInterface> GetEditorHandles() => _scopes.Select(x=>x.Key).ToList();

        public ScopeRepository(IServiceProvider rootProvider)
        {
            _rootProvider = rootProvider;
            _mainScope = rootProvider.CreateScope();
        }

        // Disposing the root provider doesn't dispose its scopes. The editors still open at exit go first, as the main
        // scope outlives them while the application runs.
        public void Dispose()
        {
            foreach (var editor in GetEditorHandles())
            {
                try
                {
                    RemoveScope(editor);
                }
                catch (Exception e)
                {
                    _logger.Here().Error(e, $"Disposing the scope of {editor.DisplayName} failed");
                }
            }

            _mainScope.Dispose();
        }

        public IServiceScope CreateScope(IEditorInterface owner)
        { 
            return CreateScope(owner.GetType(), scope =>
            {
                Add(owner, scope);
                return scope;
            });
        }

        public IEditorInterface CreateScope(Type editorType)
        {
            return CreateScope(editorType, scope =>
            {
                var instance = scope.ServiceProvider.GetRequiredService(editorType) as IEditorInterface;
                if (instance == null)
                    throw new Exception($"Type '{editorType}' is not a IEditorViewModel");

                Add(instance, scope);
                return instance;
            });
        }

        // When an editor fails to construct, nothing owns its scope, so what was already resolved in it is disposed here
        T CreateScope<T>(Type ownerType, Func<IServiceScope, T> fill)
        {
            var scope = _rootProvider.CreateScope();
            try
            {
                foreach (var ownerAware in scope.ServiceProvider.GetServices<IScopeOwnerAware>())
                    ownerAware.SetScopeOwner(ownerType);

                return fill(scope);
            }
            catch
            {
                try
                {
                    scope.Dispose();
                }
                catch (Exception e)
                {
                    _logger.Here().Error(e, $"Disposing the scope of a {ownerType} that could not be created failed");
                }

                throw;
            }
        }

        void Add(IEditorInterface owner, IServiceScope scope)
        {
            if (_scopes.ContainsKey(owner))
                throw new ArgumentException("Owner already added!");

            var scopeToken = scope.ServiceProvider.GetRequiredService<ScopeToken>();
            scopeToken.MetaData = $"Scope for {owner.DisplayName} of type {owner.GetType()}";

            _logger.Here().Information($"Adding scope for {owner.DisplayName} of type {owner.GetType()}");
            _scopes.Add(owner, new ScopeInfo(scope, scopeToken));
        }

        public void RemoveScope(IEditorInterface owner)
        {
            _logger.Here().Information($"Removing scope for {owner.DisplayName} of type {owner.GetType()}");
            var scope = _scopes[owner].Scope;
            _scopes.Remove(owner);
            scope.Dispose();
        }

        public T GetRequiredService<T>(IEditorInterface editorHandle) where T : notnull
        { 
            var found = _scopes.TryGetValue(editorHandle, out var result);
            if (found == false || result == null)
                throw new Exception($"Unable to scope '{editorHandle.DisplayName}|{editorHandle.GetType()}' when looking for {typeof(T)}");
            
            var instance = result.Scope.ServiceProvider.GetRequiredService<T>();
            return instance;
        }

        public IEditorInterface? GetEditorFromToken(ScopeToken token)
        {
            foreach (var item in _scopes)
            {
                if (item.Value.token == token)
                    return item.Key;
            }

            return null;
        }

        public T GetRequiredServiceRootScope<T>() where T : notnull
        {
            var instance = MainScope.GetRequiredService<T>();
            return instance;
        }

        public void Print()
        {
            var builder = new StringBuilder();
            builder.AppendLine($"ScopeTable info - Num Scopes:{_scopes.Count}");
            GenerateDebugString(MainScope, "MainScope", builder);
            foreach (var scope in _scopes)
                GenerateDebugString(scope.Value.Scope.ServiceProvider, $"{scope.Key.GetType()}-'{scope.Key.DisplayName}-[{scope.Value.token.ScopeId}]'", builder);

            _logger.Here().Information(builder.ToString()); 
        }

        void GenerateDebugString(IServiceProvider provider, string scopeName, StringBuilder stringBuilder)
        {
            try
            {
                stringBuilder.AppendLine($"ScopeTable for {scopeName} - ");

                // Get resolved services
                var serviceProviderType = provider.GetType();
                var resolvedServicesProperty = serviceProviderType.GetProperty("ResolvedServices", BindingFlags.NonPublic | BindingFlags.Instance);

                Guard.IsNotNull(resolvedServicesProperty, "Failed get property ResolvedServices");
                var resolved = resolvedServicesProperty.GetValue(provider);
                Guard.IsNotNull(resolved, "Failed to get value from provider");
                var resolveList = CastToObjectDictionary(resolved);


                stringBuilder.AppendLine($"\tResolvedServices[{resolveList.Count}]");
                foreach (var service in resolveList)
                    stringBuilder.AppendLine($"\t\t{ service.Value.GetType().FullName}");

                var disposablesServicesProperty = serviceProviderType.GetProperty("Disposables", BindingFlags.NonPublic | BindingFlags.Instance);
                Guard.IsNotNull(disposablesServicesProperty, "Unable to find Disposables property on ServiceProvider");
                var disposables = disposablesServicesProperty.GetValue(provider) as IList;
                Guard.IsNotNull(disposables, "Unable to cast Disposables to IList");

                stringBuilder.AppendLine($"\tDisposables[{disposables.Count}]");
                foreach (var service in disposables)
                    stringBuilder.AppendLine($"\t\t{service.GetType().FullName}");

                stringBuilder.AppendLine();
            }
            catch (Exception ex)
            {
                stringBuilder.AppendLine($"Failed to generate ScopeTable for {scopeName} due to {ex.Message}");
            }
        }

        static Dictionary<object, object> CastToObjectDictionary(object input)
        {
            // Check if the input is an IDictionary
             if (input is not IDictionary dictionary)
            {
                throw new ArgumentException("Input object is not a dictionary.", nameof(input));
            }

            var objectDictionary = new Dictionary<object, object>();

            // Use reflection to iterate over the dictionary entries
            foreach (var key in dictionary.Keys)
            {
                var value = dictionary[key];
                objectDictionary[key] = value!;
            }

            return objectDictionary;
        }

    }
}
