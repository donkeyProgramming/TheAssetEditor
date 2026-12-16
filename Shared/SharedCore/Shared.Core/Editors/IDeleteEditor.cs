namespace Shared.Core.Editors
{
    public interface IDeleteEditor : IEditor
    {
        bool CanDelete { get; }

        void Delete();
    }
}
