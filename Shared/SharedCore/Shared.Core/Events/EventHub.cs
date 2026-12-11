using Shared.Core.ErrorHandling;
using Shared.Core.ToolCreation;

namespace Shared.Core.Events
{
    // Each editor's own hub. It also gets every global event, and drops its subscribers when the editor's scope is
    // disposed, so anything that belongs to an editor subscribes here.
    public interface IEventHub
    {
        void PublishGlobalEvent<T>(T e);
        void Publish<T>(T e);

        void Register<T>(object owner, Action<T> action);
        void UnRegister(object owner);
    }


    // For services that live as long as the application. A subscriber stays here, and stays alive, until it unregisters.
    public interface IGlobalEventHub
    {
        void PublishGlobalEvent<T>(T e);
        void Register<T>(object owner, Action<T> action);
        void UnRegister(object owner);
    }

    class GlobalEventHub : EventHub, IGlobalEventHub
    {
        public GlobalEventHub(IScopeRepository scopeRepository) 
            : base(scopeRepository, nameof(IGlobalEventHub), true)
        {
            _logger = Logging.Create<GlobalEventHub>();
        }
    }

    class LocalScopeEventHub : EventHub, IEventHub
    {
        public LocalScopeEventHub(IScopeRepository scopeRepository, IScopedLogger scopedLogger) 
            : base(scopeRepository, nameof(IEventHub), false)
        {
            _logger = scopedLogger.ForContext<LocalScopeEventHub>();
        }
    }

    abstract class EventHub : IDisposable
    {
        protected ILogger _logger = Logging.Create<EventHub>();
        bool _isDisposed = false;
        
        readonly Dictionary<Type, List<(Delegate Callback, object Owner)>> _callbackList = new();
        private readonly IScopeRepository _scopeRepository;
        private readonly string _hubName;
        private readonly bool _isGlobal;

        public EventHub(IScopeRepository scopeRepository, string hubName, bool isGlobal)
        {
            _scopeRepository = scopeRepository;
            _hubName = hubName;
            _isGlobal = isGlobal;
        }


        public void PublishGlobalEvent<T>(T e)
        {
            // If gloabl, send to self and all children
            if (_isGlobal)
            {
                _logger.Here().Information($"Publshing global event {e!.GetType().Name} on {_hubName}");

                // Send to global subscribers 
                Publish(e);

                // Send to the main scope, such as the main window's pack tree
                var mainScope = _scopeRepository.GetRequiredServiceRootScope<IEventHub>();
                mainScope.Publish(e);

                // Send to all editors
                var handles = _scopeRepository.GetEditorHandles();
                foreach (var editorHandle in handles)
                {
                    var scopedEventHub = _scopeRepository.GetRequiredService<IEventHub>(editorHandle);
                    if (scopedEventHub != null)
                        scopedEventHub.Publish(e);
                }
            }
            // If local, send to global
            else
            {
                var globalEventHub = _scopeRepository.GetRequiredServiceRootScope<IGlobalEventHub>();
                if (globalEventHub != null)
                    globalEventHub.PublishGlobalEvent(e);
            }
        }

        public void Publish<T>(T instance)
        {
            // Snapshot the matching subscribers first: a callback may register or unregister
            // (for example EditorManager creating a replacement editor), which would otherwise
            // change the collections while they are enumerated.
            var subscribers = new List<(Delegate Callback, object Owner)>();
            foreach (var callbackItem in _callbackList)
            {
                if (callbackItem.Key.IsAssignableFrom(typeof(T)))
                    subscribers.AddRange(callbackItem.Value);
            }

            // Each subscriber is isolated: one that throws must not stop delivery to the rest,
            // and must not surface from the publisher (PackFileService has already applied the change).
            foreach (var subscriber in subscribers)
            {
                try
                {
                    var action = (Action<T>)subscriber.Callback;
                    action(instance);
                }
                catch (Exception ex)
                {
                    _logger.Here().Error(ex, $"Subscriber {subscriber.Owner.GetType().Name} failed to handle {typeof(T).Name} on {_hubName}");
                }
            }
        }

        public void UnRegister(object owner)
        {
            _logger.Here().Information($"UnRegistering all events from {owner.GetType().Name} from {_hubName}");

            foreach (var callbackTypeList in _callbackList)
            {
                var itemsToRemove = new List<(Delegate Callback, object Owner)>();

                foreach (var item in callbackTypeList.Value)
                {
                    if (item.Owner == owner)
                        itemsToRemove.Add(item);
                }

                foreach (var removeItem in itemsToRemove)
                    callbackTypeList.Value.Remove(removeItem);
            }
        }

        public void Register<T>(object owner, Action<T> action)
        {
            _logger.Here().Information($"Registering event {typeof(T).Name} to {owner.GetType().Name} on {_hubName}");

            if (_callbackList.ContainsKey(typeof(T)) == false)
                _callbackList.Add(typeof(T), new());

            _callbackList[typeof(T)].Add((action, owner));
        }

        public void Dispose()
        {
            if (_isDisposed == true)
                return;

            _isDisposed = true;
            _callbackList?.Clear();
        }
    }
}
