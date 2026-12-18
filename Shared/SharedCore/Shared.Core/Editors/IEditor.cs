namespace Shared.Core.Editors
{
    public interface IEditor
    {
        string DisplayName { get; set; }

        /// <summary>Called when the tab or window closes, while the editor's DI scope is still alive, so it can use
        /// its scoped services. The scope is disposed straight after, which disposes the editor too if it is
        /// <see cref="IDisposable"/>: put cleanup of what the editor owns in Dispose, and use Close for what needs
        /// the scope or for unhooking from longer-lived objects.</summary>
        void Close();
    }
}
