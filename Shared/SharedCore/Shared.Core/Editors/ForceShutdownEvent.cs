namespace Shared.Core.Editors
{
    public class ForceShutdownEvent(IEditor editorHandle)
    {
        public IEditor EditorHandle { get; private set; } = editorHandle;
    }
}
