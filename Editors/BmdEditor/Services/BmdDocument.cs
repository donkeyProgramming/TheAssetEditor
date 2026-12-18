using System.IO;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.Bmd;

namespace Editors.BmdEditor.Services
{
    /// <summary>The open BMD: the file it came from, its parsed data, undo and redo, and saving. It knows nothing of the
    /// element tree, the 3D scene or the selection; the view model shows what it holds. The selection is only an index
    /// the view model hands over with each snapshot and gets back on undo and redo.</summary>
    public sealed class BmdDocument
    {
        public const string NewFileName = "New prefab.bmd";

        readonly IFileSaveService _fileSaveService;

        // The BMD as written bytes before and after each edit
        readonly SnapshotEditHistory<int> _history;

        public BmdDocument(IFileSaveService fileSaveService, Func<int> captureSelection)
        {
            _fileSaveService = fileSaveService;
            _history = new SnapshotEditHistory<int>(() => BmdWriter.Write(Data!), captureSelection, ApplySnapshot);
            _history.Changed += () => HistoryChanged?.Invoke();
        }

        /// <summary>Null for a new BMD that hasn't been saved yet.</summary>
        public PackFile? File { get; private set; }
        public string Name { get; private set; } = NewFileName;
        string Extension => File == null ? BmdFileNames.BmdExtension : Path.GetExtension(File.Name);
        public BmdFile? Data { get; private set; }

        public bool HasUnsavedChanges => _history.HasUnsavedChanges;
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;

        /// <summary>After anything that can change <see cref="HasUnsavedChanges"/>, <see cref="CanUndo"/> or <see cref="CanRedo"/>.</summary>
        public event Action? HistoryChanged;

        /// <summary>After undo or redo replaced <see cref="Data"/>, with the selection the snapshot was taken with.</summary>
        public event Action<int>? Replaced;

        /// <summary>An edit was kept but not added to undo, because the writer can't write it yet.</summary>
        public event Action<Exception>? RecordFailed;

        /// <summary>Throws when the file doesn't parse, leaving the open BMD and where it saves to as they were.</summary>
        public void Load(PackFile file)
        {
            var bytes = file.DataSource.ReadData();
            using var stream = new MemoryStream(bytes);
            Show(new BmdParser(stream).Parse(), file, file.Name, bytes);
        }

        /// <summary>An empty WH3 prefab with no file yet; the first Save asks where to put it.</summary>
        public void New()
        {
            Show(BmdElementFactory.CreateEmptyPrefab(), null, NewFileName);
            _history.MarkUnsaved();
        }

        void Show(BmdFile parsed, PackFile? file, string name, byte[]? loadedBytes = null)
        {
            // The first undo snapshot is taken before anything changes, so a file the writer refuses can't leave the
            // document half switched. Such a file falls back to its loaded bytes.
            byte[] firstSnapshot;
            try
            {
                firstSnapshot = BmdWriter.Write(parsed);
            }
            catch when (loadedBytes != null)
            {
                firstSnapshot = loadedBytes;
            }

            File = file;
            Name = name;
            Data = parsed;
            _history.InitializeLoadedDocument(firstSnapshot);
        }

        /// <summary>Records an edit already made to <see cref="Data"/> as one undo step; inside a gesture the gesture
        /// records when it ends. Pass the selection from before an edit that took it away (a delete).</summary>
        public void RecordChange(int? selectionBefore = null) => RecordOrMarkUnrecorded(() =>
        {
            if (selectionBefore is int index)
                _history.RecordChange(index);
            else
                _history.RecordChange();
        });

        /// <summary>A gizmo drag: everything until <see cref="EndGesture"/> is one undo step.</summary>
        public void BeginGesture() => _history.BeginGesture();

        public void EndGesture() => RecordOrMarkUnrecorded(() => _history.EndGesture());

        void RecordOrMarkUnrecorded(Action record)
        {
            try
            {
                record();
            }
            catch (Exception e)
            {
                // Still unsaved; the next edit that writes records from the last good state
                _history.MarkUnrecordedChange();
                RecordFailed?.Invoke(e);
            }
        }

        public bool Undo() => _history.Undo();

        public bool Redo() => _history.Redo();

        void ApplySnapshot(byte[] bytes, int selection)
        {
            using var stream = new MemoryStream(bytes);
            Data = new BmdParser(stream).Parse();
            Replaced?.Invoke(selection);
        }

        /// <summary>Writes the BMD where it came from, as the same kind of file, or asks where a new one goes. Null when
        /// that was cancelled. Throws when the writer can't write the BMD; nothing is saved then.</summary>
        public PackFile? Save() => Save(bytes => _fileSaveService.SaveOpenFile(File, Extension, bytes));

        /// <summary>As <see cref="Save"/>, but always asks where; the document is that file from then on.</summary>
        public PackFile? SaveAs() => Save(bytes => _fileSaveService.SaveAs(Extension, bytes));

        PackFile? Save(Func<byte[], PackFile?> save)
        {
            var saved = save(BmdWriter.Write(Data!));
            if (saved == null)
                return null;

            File = saved;
            Name = saved.Name;
            _history.MarkSaved();
            return saved;
        }
    }
}
