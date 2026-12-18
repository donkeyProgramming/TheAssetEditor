namespace Shared.Core.Editors
{
    public interface ICopyPasteEditor : IEditor
    {
        bool CanCopy { get; }
        bool CanPaste { get; }

        void Copy();
        void Paste();
    }
}
