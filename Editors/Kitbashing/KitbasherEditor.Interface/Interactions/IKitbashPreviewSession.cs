namespace Editors.KitbasherEditor.Interactions
{
    /// <summary>
    /// A preview / commit / cancel session. The draft is shown live; <see cref="TryCommit"/> turns it into one undo entry,
    /// <see cref="Cancel"/> (or Dispose) restores the state from before the session.
    /// </summary>
    public interface IKitbashPreviewSession<TDraft> : IDisposable
    {
        bool TryReplacePreview(in TDraft draft);
        bool TryCommit();
        void Cancel();
    }
}
