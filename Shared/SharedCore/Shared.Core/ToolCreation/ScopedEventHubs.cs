using Shared.Core.Events;

namespace Shared.Core.ToolCreation
{
    class ScopedEventHubs(IScopeRepository scopeRepository) : IScopedEventHubs
    {
        public IEnumerable<IEventHub> GetAll()
        {
            yield return scopeRepository.GetRequiredServiceRootScope<IEventHub>();

            foreach (var editorHandle in scopeRepository.GetEditorHandles())
                yield return scopeRepository.GetRequiredService<IEventHub>(editorHandle);
        }
    }
}
