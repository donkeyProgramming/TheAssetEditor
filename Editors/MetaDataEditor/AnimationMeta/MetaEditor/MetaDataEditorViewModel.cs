using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.AnimationMeta.MetaEditor.Commands;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.AnimationMeta.Parsing;

namespace Editors.AnimationMeta.Presentation
{
    public partial class MetaDataEditorViewModel : ObservableObject, ISaveEditor, IFileEditor, IUndoRedoEditor
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly MetaDataFileParser _metaDataFileParser;
        private readonly IEventHub _eventHub;
        public ParsedMetadataFile? ParsedFile { get; private set; }
        public ParsedMetadataAttribute? SelectedAttribute { get; private set; }

        [ObservableProperty] string _displayName = "Metadata Editor";
        [ObservableProperty] MetaDataEntry? _selectedTag;
        [ObservableProperty] ObservableCollection<MetaDataEntry> _tags = [];
        [ObservableProperty] int _metaDataFileVersion;

        // Tags added, deleted, moved or pasted since the file was loaded or saved; edited values are tracked by each field.
        bool _hasStructuralChanges;

        /// <summary>Tags was rebuilt (load, new, delete, move, paste, undo). Raised once per rebuild; Tags' own
        /// CollectionChanged fires once per tag.</summary>
        public event Action? TagsRebuilt;

        // The file as written bytes before and after each edit (a field, a tag added, deleted, moved or pasted, a move
        // or turn in SuperView's 3D view); the selection is the selected tag's index
        readonly SnapshotEditHistory<int> _history;
        bool _notRecording;
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;
        public event Action? HistoryChanged;

        /// <summary>False where a host has its own Undo/Redo and picks the file itself (SuperView)</summary>
        [ObservableProperty] bool _isStandalone = true;

        public bool HasUnsavedChanges
        {
            get
            {
                if (_hasStructuralChanges || _history.HasUnsavedChanges)
                    return true;
                foreach (var tag in Tags)
                {
                    foreach(var variable in tag.Variables)
                    {
                        if (variable.IsModified)
                            return true;
                       
                    }
                }
                return false;
                    
            }
            set 
            {
                _hasStructuralChanges = value;
                if (value == false)
                {
                    foreach (var tag in Tags)
                    {
                        foreach (var variable in tag.Variables)
                            variable.IsModified = false;
                    }
                    // Last, as it announces the change
                    _history.MarkSaved();
                }
            }

        }
        public PackFile CurrentFile { get; set; }

        public MetaDataEditorViewModel(IUiCommandFactory uiCommandFactory, MetaDataFileParser metaDataFileParser, IEventHub eventHub)
        {
            _uiCommandFactory = uiCommandFactory;
            _metaDataFileParser = metaDataFileParser;
            _eventHub = eventHub;

            _history = new SnapshotEditHistory<int>(
                () => _metaDataFileParser.GenerateBytes(MetaDataFileVersion, ParsedFile!),
                () => SelectedTag == null ? -1 : Tags.IndexOf(SelectedTag),
                ApplySnapshot);
            _history.Changed += () =>
            {
                OnPropertyChanged(nameof(CanUndo));
                OnPropertyChanged(nameof(CanRedo));
                OnPropertyChanged(nameof(HasUnsavedChanges));
                HistoryChanged?.Invoke();
            };
            _eventHub.Register<MetaDataAttributeChangedEvent>(this, _ => Edited());
        }

        /// <summary>Records an edit already made to the file as one undo step, if it changed the file</summary>
        public void Edited(int? selectedIndexBefore = null)
        {
            if (_notRecording || ParsedFile == null || !_history.HasDocument)
                return;
            try
            {
                if (selectedIndexBefore is int index)
                    _history.RecordChange(index);
                else
                    _history.RecordChange();
            }
            catch (Exception)
            {
                // A tag that can't be written yet; still unsaved, and the next edit that writes records from the last good state
                _history.MarkUnrecordedChange();
            }
        }

        void ApplySnapshot(byte[] bytes, int selectedIndex)
        {
            _notRecording = true;
            try
            {
                ParsedFile = _metaDataFileParser.ParseFile(bytes);
                MetaDataFileVersion = ParsedFile.Version;
                SelectedTag = null;
                Tags.Clear();
                UpdateView();
                _hasStructuralChanges = false;
                SelectedTag = selectedIndex >= 0 && selectedIndex < Tags.Count ? Tags[selectedIndex] : null;
            }
            finally
            {
                _notRecording = false;
            }
            // Previews of the file (SuperView's markers) redraw from it
            _eventHub.Publish(new MetaDataAttributeChangedEvent());
        }

        [RelayCommand]
        public void Undo()
        {
            global::Shared.Ui.Common.WpfHelpers.CommitFocusedTextBox();
            _history.Undo();
        }

        [RelayCommand]
        public void Redo()
        {
            global::Shared.Ui.Common.WpfHelpers.CommitFocusedTextBox();
            _history.Redo();
        }

        partial void OnSelectedTagChanged(MetaDataEntry? value)
        {
            if(value == null)
            
                SelectedAttribute = null;
            else
                SelectedAttribute = value._input;

            _eventHub.Publish(new SelecteMetaDataAttributeChangedEvent());
        }

        public bool Save() => _uiCommandFactory.Create<SaveCommand>().Execute(this);
        public void Close() { }

        public void LoadFile(PackFile? file)
        {
            if (file == CurrentFile)
                return;

            _notRecording = true;
            try
            {
                LoadFileWithoutRecording(file);
            }
            finally
            {
                _notRecording = false;
            }
            NewActionCommand.NotifyCanExecuteChanged();
            PasteActionCommand.NotifyCanExecuteChanged();
            SaveActionCommand.NotifyCanExecuteChanged();
            if (ParsedFile == null)
                _history.Clear();
            else
                _history.InitializeFromCurrent();
        }

        void LoadFileWithoutRecording(PackFile? file)
        {
            // Throws before anything changes if it can't be read, so a save can't write the open file's tags over it
            var parsedFile = file == null ? null : _metaDataFileParser.ParseFile(file.DataSource.ReadData());

            CurrentFile = file;
            DisplayName = file == null ? "Metadata Editor" : file.Name;

            ParsedFile = parsedFile;
            if (parsedFile == null)
            {
                SelectedAttribute = null;
                Tags.Clear();
                SelectedTag = null;
            }
            else
            {
                MetaDataFileVersion = parsedFile.Version;
            }

            Tags.Clear();
            UpdateView();
            _hasStructuralChanges = false;
        }

        /// <param name="selectedIndexBefore">For a delete: the tag selected before it, which undo selects again</param>
        public void UpdateView(int? selectedIndexBefore = null)
        {
            BuildTags();
            TagsRebuilt?.Invoke();
            Edited(selectedIndexBefore);
        }

        void BuildTags()
        {
            if (ParsedFile != null && !Tags.Select(x => (object)x._input).SequenceEqual(ParsedFile.Attributes))
                _hasStructuralChanges = true;
            Tags.Clear();
            if (ParsedFile == null)
                return;

            foreach (var metadataEntry in ParsedFile.Attributes)
            {
                if (metadataEntry is ParsedUnknownMetadataAttribute uknMeta)
                {
                    var desc = _metaDataFileParser.GetDatabase().GetDescriptionSafe(uknMeta.DisplayName);
                    Tags.Add(new MetaDataEntry(uknMeta, desc, _eventHub, false));
                }
                else if (metadataEntry is ParsedMetadataAttribute parsedKnownAttribute)
                {
                    var desc = _metaDataFileParser.GetDatabase().GetDescriptionSafe(parsedKnownAttribute.DisplayName);
                    Tags.Add(new MetaDataEntry(parsedKnownAttribute, desc, _eventHub, true));
                }
                else
                    throw new Exception($"{metadataEntry.GetType()} is not a known type for {nameof(MetaDataEditorViewModel)}");
            }
        }

        // After the 3D view moved or turned a tag: its fields show the new values, and, unless the change was
        // cancelled, its position and orientation count as unsaved edits.
        public void RefreshAttributeValues(ParsedMetadataAttribute source, bool countAsEdit)
        {
            var tag = Tags.FirstOrDefault(x => ReferenceEquals(x._input, source));
            if (tag == null)
                return;

            foreach (var variable in tag.Variables)
            {
                var changed = variable.RefreshFromTarget();
                if (countAsEdit && (changed || variable is VectorAttributeViewModel or OrientationAttributeViewModel))
                    variable.IsModified = true;
            }
            if (countAsEdit)
                Edited();
        }

        bool HasFile => ParsedFile != null;
        [RelayCommand] void MoveUpAction() => _uiCommandFactory.Create<MoveEntryCommand>().ExecuteUp(this);
        [RelayCommand] void MoveDownAction() => _uiCommandFactory.Create<MoveEntryCommand>().ExecuteDown(this);
        [RelayCommand] void DeleteAction() => _uiCommandFactory.Create<DeleteEntryCommand>(x => x.Configure(this)).Execute();
        [RelayCommand(CanExecute = nameof(HasFile))] void NewAction() => _uiCommandFactory.Create<NewEntryCommand>(x => x.Configure(this)).Execute();
        [RelayCommand(CanExecute = nameof(HasFile))] void PasteAction() => _uiCommandFactory.Create<CopyPastCommand>().ExecutePaste(this);
        [RelayCommand] void CopyAction() => _uiCommandFactory.Create<CopyPastCommand>().ExecuteCopy(this);
        [RelayCommand] void OpenAction() => _uiCommandFactory.Create<OpenMetaFileCommand>().Execute(this);
        [RelayCommand(CanExecute = nameof(HasFile))] void SaveAction() =>_uiCommandFactory.Create<SaveCommand>().Execute(this);
    }
}

