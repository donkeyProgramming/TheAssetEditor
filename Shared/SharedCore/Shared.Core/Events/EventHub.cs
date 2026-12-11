using Shared.Core.ErrorHandling;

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

    /// <summary>An event that asks its subscribers something before the publisher acts, as whether a pack may close.
    /// A subscriber that throws one of these stops the publish and the exception reaches the publisher: an answer that
    /// failed must not count as a yes.</summary>
    public interface IQuestionEvent;

    /// <summary>The hubs a global event is passed on to. Whatever owns the scopes implements it.</summary>
    interface IScopedEventHubs
    {
        /// <summary>The main scope's hub, such as the main window's pack tree listens to, then each open editor's.</summary>
        IEnumerable<IEventHub> GetAll();
    }

    class GlobalEventHub : EventHub, IGlobalEventHub
    {
        private readonly IScopedEventHubs _scopedEventHubs;

        public GlobalEventHub(IScopedEventHubs scopedEventHubs)
            : base(nameof(IGlobalEventHub))
        {
            _logger = Logging.Create<GlobalEventHub>();
            _scopedEventHubs = scopedEventHubs;
        }

        public void PublishGlobalEvent<T>(T e)
        {
            _logger.Here().Information($"Publshing global event {e!.GetType().Name} on {_hubName}");

            Publish(e);
            foreach (var hub in _scopedEventHubs.GetAll())
                hub.Publish(e);
        }
    }

    class LocalScopeEventHub : EventHub, IEventHub
    {
        private readonly IGlobalEventHub _globalEventHub;

        public LocalScopeEventHub(IGlobalEventHub globalEventHub, IScopedLogger scopedLogger)
            : base(nameof(IEventHub))
        {
            _logger = scopedLogger.ForContext<LocalScopeEventHub>();
            _globalEventHub = globalEventHub;
        }

        public void PublishGlobalEvent<T>(T e) => _globalEventHub.PublishGlobalEvent(e);
    }

    abstract class EventHub : IDisposable
    {
        protected ILogger _logger = Logging.Create<EventHub>();
        bool _isDisposed = false;
        
        readonly Dictionary<Type, List<(Delegate Callback, object Owner)>> _callbackList = new();
        protected readonly string _hubName;

        public EventHub(string hubName)
        {
            _hubName = hubName;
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
            // A question is the exception: nothing has happened yet, and a failed answer must not let it go ahead.
            foreach (var subscriber in subscribers)
            {
                try
                {
                    var action = (Action<T>)subscriber.Callback;
                    action(instance);
                }
                catch (Exception ex) when (instance is not IQuestionEvent)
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
