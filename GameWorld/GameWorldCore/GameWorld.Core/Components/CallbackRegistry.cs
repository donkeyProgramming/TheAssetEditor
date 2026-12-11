namespace GameWorld.Core.Components
{
    internal sealed class CallbackRegistry<T> where T : Delegate
    {
        private readonly object _gate = new();
        private Registration[] _registrations = [];

        internal IDisposable Register(T callback)
        {
            ArgumentNullException.ThrowIfNull(callback);
            var registration = new Registration(this, callback);
            lock (_gate)
                Volatile.Write(ref _registrations, [.. _registrations, registration]);
            return registration;
        }

        internal IEnumerable<T> GetCallbacks()
        {
            foreach (var registration in Volatile.Read(ref _registrations))
                yield return registration.Callback;
        }

        private void Remove(Registration registration)
        {
            lock (_gate)
                Volatile.Write(ref _registrations, _registrations.Where(entry => entry != registration).ToArray());
        }

        private sealed class Registration(CallbackRegistry<T> owner, T callback) : IDisposable
        {
            private CallbackRegistry<T>? _owner = owner;
            internal T Callback { get; } = callback;

            public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Remove(this);
        }
    }
}
