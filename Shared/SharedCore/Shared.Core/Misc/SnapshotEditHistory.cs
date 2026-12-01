namespace Shared.Core.Misc
{
    /// <summary>
    /// Undo/redo for an editor whose document can be written to bytes. Each step stores the whole
    /// document before and after the change, so any edit undoes the same way and an undone document
    /// is exactly what would have been saved. <typeparamref name="TSelection"/> is what was selected
    /// when a snapshot was taken, handed back with it on undo/redo.
    /// <para/>
    /// A gesture (a mouse drag, or an edit made of several data changes) becomes one step: changes
    /// recorded while it is active are folded into the step made when it ends.
    /// </summary>
    public class SnapshotEditHistory<TSelection>
    {
        public const int DefaultMaxSteps = 100;
        public const long DefaultMaxBytes = 256L * 1024 * 1024;

        readonly Func<byte[]> _captureSnapshot;
        readonly Func<TSelection> _captureSelection;
        readonly Action<byte[], TSelection> _applySnapshot;
        readonly int _maxSteps;
        readonly long _maxBytes;

        readonly LinkedList<Step> _undo = new();
        readonly Stack<Step> _redo = new();

        byte[]? _current;
        long _currentSnapshotStateId;
        long _currentStateId;
        long _lastStateId;
        long _savedStateId;

        bool _gestureActive;
        byte[]? _gestureStartSnapshot;
        long _gestureStartStateId;
        TSelection _gestureStartSelection = default!;

        /// <summary>Raised after anything that can change <see cref="CanUndo"/>, <see cref="CanRedo"/>
        /// or <see cref="HasUnsavedChanges"/>.</summary>
        public event Action? Changed;

        public SnapshotEditHistory(
            Func<byte[]> captureSnapshot,
            Func<TSelection> captureSelection,
            Action<byte[], TSelection> applySnapshot,
            int maxSteps = DefaultMaxSteps,
            long maxBytes = DefaultMaxBytes)
        {
            _captureSnapshot = captureSnapshot;
            _captureSelection = captureSelection;
            _applySnapshot = applySnapshot;
            _maxSteps = maxSteps;
            _maxBytes = maxBytes;
        }

        public bool CanUndo => !_gestureActive && (_undo.Count > 0 || HasUnrecordedChange);
        public bool CanRedo => !_gestureActive && _redo.Count > 0;
        public bool HasUnsavedChanges => _currentStateId != _savedStateId;
        public bool IsGestureActive => _gestureActive;
        public bool HasDocument => _current != null;

        // The document has a change MarkUnrecordedChange kept, so it no longer matches _current
        bool HasUnrecordedChange => _current != null && _currentStateId != _currentSnapshotStateId;

        /// <summary>Starts a fresh history for a newly loaded document. <paramref name="loadedBytes"/>
        /// are the file as loaded, so undoing every step returns to exactly that file.</summary>
        public void InitializeLoadedDocument(byte[] loadedBytes)
        {
            _current = (byte[])loadedBytes.Clone();
            _undo.Clear();
            _redo.Clear();
            _currentStateId = _currentSnapshotStateId = _lastStateId = _savedStateId = 0;
            _gestureActive = false;
            _gestureStartSnapshot = null;
            Changed?.Invoke();
        }

        /// <summary>Starts a fresh history from the document as it is now.</summary>
        public void InitializeFromCurrent() => InitializeLoadedDocument(_captureSnapshot());

        /// <summary>No document: nothing to record, undo or redo.</summary>
        public void Clear()
        {
            _current = null;
            _undo.Clear();
            _redo.Clear();
            _currentStateId = _currentSnapshotStateId = _lastStateId = _savedStateId = 0;
            _gestureActive = false;
            _gestureStartSnapshot = null;
            Changed?.Invoke();
        }

        public void MarkSaved()
        {
            _savedStateId = _currentStateId;
            Changed?.Invoke();
        }

        /// <summary>Marks the document as it is now unsaved (a new document with no file yet),
        /// without anything to undo.</summary>
        public void MarkUnsaved()
        {
            _savedStateId = -1;
            Changed?.Invoke();
        }

        /// <summary>Marks the document changed when the change could not be captured as a
        /// snapshot. No step is recorded; the next successful one starts from the last good
        /// snapshot, and Undo first goes back to that snapshot.</summary>
        public void MarkUnrecordedChange()
        {
            _currentStateId = ++_lastStateId;
            _redo.Clear();
            Changed?.Invoke();
        }

        public void BeginGesture()
        {
            if (_current == null || _gestureActive)
                return;

            _gestureActive = true;
            _gestureStartSnapshot = _current;
            _gestureStartStateId = _currentSnapshotStateId;
            _gestureStartSelection = _captureSelection();
            Changed?.Invoke();
        }

        /// <summary>Ends the active gesture, recording one step if the document changed.</summary>
        public bool EndGesture()
        {
            if (!_gestureActive)
                return false;

            _gestureActive = false;
            _gestureStartSnapshot = null;
            var recorded = Record(_gestureStartSelection);
            Changed?.Invoke();
            return recorded;
        }

        /// <summary>Ends the active gesture and puts the document back as it was when it began.</summary>
        public void CancelGesture()
        {
            if (!_gestureActive)
                return;

            _gestureActive = false;
            var snapshot = _gestureStartSnapshot!;
            _gestureStartSnapshot = null;
            _currentStateId = _currentSnapshotStateId = _gestureStartStateId;
            _current = snapshot;
            _applySnapshot((byte[])snapshot.Clone(), _gestureStartSelection);
            Changed?.Invoke();
        }

        /// <summary>Records one step for a change that has already been made to the document.
        /// Inside a gesture this does nothing; the gesture records when it ends.</summary>
        public bool RecordChange() => RecordChange(_captureSelection());

        /// <summary>As <see cref="RecordChange()"/>, for a change that took away what was selected (a delete):
        /// undo selects <paramref name="selectionBefore"/> again.</summary>
        public bool RecordChange(TSelection selectionBefore)
        {
            if (_gestureActive)
                return false;
            var recorded = Record(selectionBefore);
            if (recorded)
                Changed?.Invoke();
            return recorded;
        }

        bool Record(TSelection selectionBefore)
        {
            if (_current == null)
                return false;

            var next = _captureSnapshot();
            if (_current.AsSpan().SequenceEqual(next))
                return false;

            var stateId = ++_lastStateId;
            _undo.AddLast(new Step(_current, next, _currentSnapshotStateId, stateId, selectionBefore, _captureSelection()));
            _redo.Clear();
            TrimToBudget();

            _current = next;
            _currentStateId = _currentSnapshotStateId = stateId;
            return true;
        }

        // Consecutive steps share their byte arrays (one step's After is the next one's Before),
        // so the undo list holds about one document per step.
        void TrimToBudget()
        {
            while (_undo.Count > _maxSteps)
                _undo.RemoveFirst();

            var bytes = _undo.Sum(x => (long)x.After.Length);
            while (_undo.Count > 1 && bytes > _maxBytes)
            {
                bytes -= _undo.First!.Value.After.Length;
                _undo.RemoveFirst();
            }
        }

        public bool Undo()
        {
            if (!CanUndo)
                return false;

            // A change that couldn't be captured is undone on its own, back to the last good snapshot
            if (HasUnrecordedChange)
            {
                Apply(_current!, _currentSnapshotStateId, _captureSelection());
                return true;
            }

            var step = _undo.Last!.Value;
            _undo.RemoveLast();
            _redo.Push(step);
            Apply(step.Before, step.BeforeStateId, step.SelectionBefore);
            return true;
        }

        public bool Redo()
        {
            if (!CanRedo)
                return false;

            var step = _redo.Pop();
            _undo.AddLast(step);
            Apply(step.After, step.AfterStateId, step.SelectionAfter);
            return true;
        }

        void Apply(byte[] snapshot, long stateId, TSelection selection)
        {
            _current = snapshot;
            _currentStateId = _currentSnapshotStateId = stateId;
            _applySnapshot((byte[])snapshot.Clone(), selection);
            Changed?.Invoke();
        }

        sealed record Step(
            byte[] Before,
            byte[] After,
            long BeforeStateId,
            long AfterStateId,
            TSelection SelectionBefore,
            TSelection SelectionAfter);
    }
}
