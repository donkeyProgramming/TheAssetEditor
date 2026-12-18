namespace Shared.Core.Editors
{
    /// <summary>Global. The editor opened other files than it had when it was created, so AE can follow them.</summary>
    public record EditorFilesOpenedEvent(IEditor Editor);
}
