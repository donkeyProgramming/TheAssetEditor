namespace Shared.Core.Editors
{
    /// <summary>An editor with its own undo history. AE undoes and redoes through <see cref="EditorUndoRedoService"/> from
    /// the Edit menu.</summary>
    public interface IUndoRedoEditor : IEditor
    {
        bool CanUndo { get; }
        bool CanRedo { get; }

        string? UndoDescription => null;
        string? RedoDescription => null;

        /// <summary>Undoes as the editor's own Undo does, including what it does first, such as keeping typed text or asking
        /// before dropping it. Does nothing when there is nothing to undo.</summary>
        void Undo();

        /// <summary>As <see cref="Undo"/>, for Redo.</summary>
        void Redo();
    }
}
