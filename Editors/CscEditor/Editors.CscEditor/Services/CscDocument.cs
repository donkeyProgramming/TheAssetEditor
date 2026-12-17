using Editors.CscEditor.Data;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;

namespace Editors.CscEditor.Services
{
    /// <summary>The open composite scene: the file it came from, its parsed scene, undo and redo, and saving. It knows
    /// nothing of the element tree, the 3D scene or playback; the view model shows what it holds. The selection is only
    /// a <see cref="CscSelectionSnapshot"/> the view model hands over with each snapshot and gets back on undo and redo.</summary>
    public sealed class CscDocument
    {
        public const string NewFileName = "New scene.csc";

        readonly IFileSaveService _fileSaveService;
        readonly CscEditHistory _history;
        bool _applyingSnapshot;

        public CscDocument(IFileSaveService fileSaveService, Func<CscSelectionSnapshot> captureSelection)
        {
            _fileSaveService = fileSaveService;
            _history = new CscEditHistory(() => Data == null ? [] : CscSceneWriter.Write(Data), captureSelection, ApplySnapshot);
            _history.Changed += () => HistoryChanged?.Invoke();
        }

        /// <summary>Null for a new scene that hasn't been saved yet.</summary>
        public PackFile? File { get; private set; }
        public string Name { get; private set; } = NewFileName;
        public CscScene? Data { get; private set; }

        public bool HasUnsavedChanges => Data != null && _history.HasUnsavedChanges;
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;

        /// <summary>After anything that can change <see cref="HasUnsavedChanges"/>, <see cref="CanUndo"/> or <see cref="CanRedo"/>.</summary>
        public event Action? HistoryChanged;

        /// <summary>After undo or redo replaced <see cref="Data"/>, with the selection the snapshot was taken with. Edits
        /// recorded while this runs are ignored: they are the view catching up, not changes.</summary>
        public event Action<CscSelectionSnapshot>? Replaced;

        /// <summary>A change was kept but not added to undo, because the scene could not be written.</summary>
        public event Action<Exception>? RecordFailed;

        /// <summary>Throws when the file doesn't parse, leaving the open scene and where it saves to as they were.</summary>
        public void Load(PackFile file) => Load(file.DataSource.ReadData(), file, file.Name);

        /// <summary>An empty scene with no file yet; the first Save asks where to put it.</summary>
        public void New()
        {
            Load(CscScene.CreateEmpty(), null, NewFileName);
            _history.MarkUnsaved();
        }

        void Load(byte[] bytes, PackFile? file, string name)
        {
            var scene = CscScene.Load(bytes);
            File = file;
            Name = name;
            Data = scene;
            _history.InitializeLoadedDocument(bytes);
        }

        /// <summary>Undo or redo is putting a recorded scene back; the edits the view makes meanwhile are not changes.</summary>
        public bool IsApplyingSnapshot => _applyingSnapshot;

        /// <summary>Records the change just made as one undo step, or folds it into the active gesture.</summary>
        public void RecordChange()
        {
            if (_applyingSnapshot)
                return;
            RecordOrMarkUnrecorded(() => _history.RecordChange());
        }

        /// <summary>A curve or gizmo drag: everything until <see cref="EndGesture"/> is one undo step.</summary>
        public void BeginGesture() => _history.BeginGesture();

        public void EndGesture() => RecordOrMarkUnrecorded(() => _history.EndGesture());

        /// <summary>Runs a change made of several parts (a structural edit) as one undo step.</summary>
        public void RunAsOneStep(Action change)
        {
            var ownsGesture = !_history.IsGestureActive;
            if (ownsGesture)
                BeginGesture();
            try
            {
                change();
            }
            finally
            {
                if (ownsGesture)
                    EndGesture();
            }
        }

        void RecordOrMarkUnrecorded(Action record)
        {
            try
            {
                record();
            }
            catch (Exception e)
            {
                _history.MarkUnrecordedChange();
                RecordFailed?.Invoke(e);
            }
        }

        public bool Undo() => _history.Undo();

        public bool Redo() => _history.Redo();

        void ApplySnapshot(byte[] snapshot, CscSelectionSnapshot selection)
        {
            _applyingSnapshot = true;
            try
            {
                Data = CscScene.Load(snapshot);
                Replaced?.Invoke(selection);
            }
            finally
            {
                _applyingSnapshot = false;
            }
        }

        /// <summary>Writes the scene where it came from, or asks where a new one goes. Null when that was cancelled.
        /// Throws when the scene can't be written; nothing is saved then.</summary>
        public PackFile? Save() => Save(bytes => _fileSaveService.SaveOpenFile(File, ".csc", bytes));

        /// <summary>As <see cref="Save"/>, but always asks where; the document is that file from then on.</summary>
        public PackFile? SaveAs() => Save(bytes => _fileSaveService.SaveAs(".csc", bytes));

        PackFile? Save(Func<byte[], PackFile?> save)
        {
            var saved = save(CscSceneWriter.Write(Data!));
            if (saved == null)
                return null;

            File = saved;
            Name = saved.Name;
            _history.MarkSaved();
            return saved;
        }
    }
}
