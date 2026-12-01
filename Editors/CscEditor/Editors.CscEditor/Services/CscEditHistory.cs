using System;
using Shared.Core.Misc;

namespace Editors.CscEditor.Services
{
    /// <summary>What was selected when a snapshot was taken, restored with it on undo/redo.</summary>
    public readonly record struct CscSelectionSnapshot(bool IsSceneRoot, int? ElementId)
    {
        public static CscSelectionSnapshot None => new(false, null);
        public static CscSelectionSnapshot Root => new(true, null);
        public static CscSelectionSnapshot Element(int id) => new(false, id);
    }

    /// <summary>Undo/redo for the CSC editor: the scene as written .csc bytes, with the selected element.</summary>
    public sealed class CscEditHistory(
        Func<byte[]> captureSnapshot,
        Func<CscSelectionSnapshot> captureSelection,
        Action<byte[], CscSelectionSnapshot> applySnapshot)
        : SnapshotEditHistory<CscSelectionSnapshot>(captureSnapshot, captureSelection, applySnapshot)
    {
        public const int MaxSteps = DefaultMaxSteps;
    }
}
