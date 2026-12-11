namespace Shared.Core.DependencyInjection
{
    public class ScopeToken
    { 
        private static int _scopeCounter = 0;

        public string MetaData { get; set; } = string.Empty;
        public int ScopeId { get; private set; }

        public ScopeToken()
        {
            ScopeId = _scopeCounter++;
        }
    }
}
