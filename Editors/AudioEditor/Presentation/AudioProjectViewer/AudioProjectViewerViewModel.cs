using System.Collections.ObjectModel;
using System.Data;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.Audio.AudioEditor.Commands.AudioProjectViewer;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.AudioEditor.Events;
using Editors.Audio.AudioEditor.Events.AudioProjectExplorer;
using Editors.Audio.AudioEditor.Events.AudioProjectViewer.Shortcuts;
using Editors.Audio.AudioEditor.Events.AudioProjectViewer.Table;
using Editors.Audio.AudioEditor.Presentation.AudioProjectViewer.Table;
using Editors.Audio.AudioEditor.Presentation.Shared.Table;
using Editors.Audio.Shared.AudioProject.Models;
using Editors.Audio.Shared.Storage;
using Shared.Core.Events;
using Shared.Ui.Common;

namespace Editors.Audio.AudioEditor.Presentation.AudioProjectViewer
{
    public partial class AudioProjectViewerViewModel : ObservableObject
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IEventHub _eventHub;
        private readonly IAudioEditorStateService _audioEditorStateService;
        private readonly IViewerTableServiceFactory _tableServiceFactory;
        private readonly IAudioRepository _audioRepository;

        private readonly ILogger _logger = Logging.Create<AudioProjectViewerViewModel>();

        [ObservableProperty] private string _viewerLabel;
        [ObservableProperty] private string _dataGridTag;
        [ObservableProperty] private DataTable _table = new();
        [ObservableProperty] private ObservableCollection<DataGridColumn> _dataGridColumns = [];
        [ObservableProperty] public ObservableCollection<SoundBank> _soundBanks;
        [ObservableProperty] public List<DataRow> _selectedRows = [];
        [ObservableProperty] private AudioProjectTreeNode _selectedAudioProjectExplorerNode;
        [ObservableProperty] private bool _isUpdateRowButtonEnabled = false;
        [ObservableProperty] private bool _isRemoveRowButtonEnabled = false;
        [ObservableProperty] private bool _isCopyEnabled = false;
        [ObservableProperty] private bool _isPasteEnabled = false;
        [ObservableProperty] private bool _isContextMenuPasteVisible = false;
        [ObservableProperty] private bool _isContextMenuCopyVisible = false;
        [ObservableProperty] private bool _isViewerVisible = false;

        public AudioProjectViewerViewModel(
            IUiCommandFactory uiCommandFactory,
            IEventHub eventHub,
            IAudioEditorStateService audioEditorStateService,
            IViewerTableServiceFactory tableServiceFactory,
            IAudioRepository audioRepository)
        {
            _uiCommandFactory = uiCommandFactory;
            _eventHub = eventHub;
            _audioEditorStateService = audioEditorStateService;
            _tableServiceFactory = tableServiceFactory;
            _audioRepository = audioRepository;

            ViewerLabel = $"Audio Project Viewer";

            _eventHub.Register<AudioProjectLoadedEvent>(this, OnAudioProjectInitialised);
            _eventHub.Register<AudioProjectExplorerNodeSelectedEvent>(this, OnAudioProjectExplorerNodeSelected);
            _eventHub.Register<ViewerTableColumnAddRequestedEvent>(this, OnViewerTableColumnAddRequested);
            _eventHub.Register<ViewerTableRowAddRequestedEvent>(this, OnViewerTableRowAddRequested);
            _eventHub.Register<ViewerTableRowRemoveRequestedEvent>(this, OnViewerTableRowRemoveRequested);
            _eventHub.Register<ViewerCopyRowsShortcutActivatedEvent>(this, OnViewerCopyRowsShortcutActivated);
            _eventHub.Register<ViewerPasteRowsShortcutActivatedEvent>(this, OnViewerPasteRowsShortcutActivated);
            _eventHub.Register<ViewerDataGridColumnAddedEvent>(this, OnViewerDataGridColumnAdded);
            _eventHub.Register<ViewerRemoveRowsShortcutActivatedEvent>(this, OnViewerRemoveRowsShortcutActivated);
            _eventHub.Register<ViewerEditRowShortcutActivatedEvent>(this, OnViewerEditRowShortcutActivated);
        }

        private void OnAudioProjectInitialised(AudioProjectLoadedEvent e)
        {
            ResetViewerVisibility();
            ResetViewerLabel();
            ResetButtonEnablement();
            ResetContextMenuVisibility();
            ResetTable();
        }

        public void OnAudioProjectExplorerNodeSelected(AudioProjectExplorerNodeSelectedEvent e)
        {
            var selectedAudioProjectExplorerNode = e.TreeNode;
            SelectedAudioProjectExplorerNode = selectedAudioProjectExplorerNode;

            ResetViewerVisibility();
            ResetViewerLabel();
            ResetButtonEnablement();
            ResetContextMenuVisibility();
            ResetTable();

            if (selectedAudioProjectExplorerNode.IsActionEvent())
            {
                SetViewerVisible();
                SetViewerLabel(selectedAudioProjectExplorerNode.Name);
                LoadTable(selectedAudioProjectExplorerNode.Type);
            }
            else if (selectedAudioProjectExplorerNode.IsDialogueEvent())
            {
                SetViewerVisible();
                SetViewerLabel(WpfHelpers.DuplicateUnderscores(selectedAudioProjectExplorerNode.Name));
                LoadTable(selectedAudioProjectExplorerNode.Type);

                SetContextMenuVisible();
                SetCopyEnablement();
                SetPasteEnablement();
            }
            else if (selectedAudioProjectExplorerNode.IsStateGroup())
            {
                SetViewerVisible();
                SetViewerLabel(WpfHelpers.DuplicateUnderscores(selectedAudioProjectExplorerNode.Name));
                LoadTable(selectedAudioProjectExplorerNode.Type);
            }
            else
                return;

            _logger.Here().Information($"Loaded {selectedAudioProjectExplorerNode.Type}: {selectedAudioProjectExplorerNode.Name}");
        }

        private void OnViewerTableColumnAddRequested(ViewerTableColumnAddRequestedEvent e) => AddTableColumn(e.Column);

        public void AddTableColumn(DataColumn column)
        {
            if (!Table.Columns.Contains(column.ColumnName))
                Table.Columns.Add(column);
        }

        private void OnViewerTableRowAddRequested(ViewerTableRowAddRequestedEvent e) => AddTableRow(e.Row);

        public void AddTableRow(DataRow row)
        {
            var selectedAudioProjectExplorerNode = _audioEditorStateService.SelectedAudioProjectExplorerNode;
            if (selectedAudioProjectExplorerNode.IsActionEvent())
                TableHelpers.InsertRowAlphabeticallyByActionEventName(Table, row);
            else if (selectedAudioProjectExplorerNode.IsDialogueEvent())
                TableHelpers.InsertRowAlphabeticallyByStatePathName(Table, row, _audioRepository, selectedAudioProjectExplorerNode.Name);
            else if (selectedAudioProjectExplorerNode.IsStateGroup())
                TableHelpers.InsertRowAlphabeticallyByStateName(Table, row);

            _logger.Here().Information($"Added {selectedAudioProjectExplorerNode.Type} row to Audio Project Viewer table for {selectedAudioProjectExplorerNode.Name}");
        }

        private void OnViewerTableRowRemoveRequested(ViewerTableRowRemoveRequestedEvent e) => RemoveTableRow(e.Row);

        public void RemoveTableRow(DataRow row)
        {
            Table.Rows.Remove(row);

            var selectedAudioProjectExplorerNode = _audioEditorStateService.SelectedAudioProjectExplorerNode;
            _logger.Here().Information($"Removed {selectedAudioProjectExplorerNode.Type} row from Audio Project Viewer table for {selectedAudioProjectExplorerNode.Name}");
        }

        public void OnViewerCopyRowsShortcutActivated(ViewerCopyRowsShortcutActivatedEvent e)
        {
            if (_audioEditorStateService.SelectedViewerRows != null && _audioEditorStateService.SelectedViewerRows.Count > 0)
                CopyRows();
        }

        [RelayCommand] public void CopyRows()
        {
            if (!IsCopyEnabled)
                return;

            // Copies, as the table is cleared when another node is selected
            var selectedRows = _audioEditorStateService.SelectedViewerRows;
            var copiedRows = selectedRows[0].Table.Clone();
            foreach (var row in selectedRows)
                copiedRows.ImportRow(row);

            _audioEditorStateService.StoreCopiedViewerRows(copiedRows.AsEnumerable().ToList());
            _audioEditorStateService.StoreCopiedFromAudioProjectExplorerNode(_audioEditorStateService.SelectedAudioProjectExplorerNode);
            SetPasteEnablement();
        }

        public void OnViewerPasteRowsShortcutActivated(ViewerPasteRowsShortcutActivatedEvent e)
        {
            if (_audioEditorStateService.CopiedViewerRows != null && _audioEditorStateService.CopiedViewerRows.Count != 0)
                PasteRows();
        }

        [RelayCommand] public void PasteRows()
        {
            if (!IsPasteEnabled)
                return;

            _uiCommandFactory.Create<PasteViewerRowsCommand>(x => x.Configure(_audioEditorStateService.CopiedViewerRows)).Execute();
            SetPasteEnablement();
        }

        private void OnViewerDataGridColumnAdded(ViewerDataGridColumnAddedEvent e) => AddDataGridColumns(e.Column);

        private void AddDataGridColumns(DataGridColumn column)
        {
            if (column is null)
                return;

            // Prevent the same instance being added twice
            if (DataGridColumns.Contains(column))
                return;

            // Prevent two different instances with the same header text
            var headerText = column.Header?.ToString() ?? string.Empty;
            if (DataGridColumns.Any(column => string.Equals(column.Header?.ToString(), headerText, StringComparison.Ordinal)))
                return;

            DataGridColumns.Add(column);
        }

        partial void OnSelectedRowsChanged(List<DataRow> value)
        {
            _audioEditorStateService.StoreSelectedViewerRows(SelectedRows);

            _eventHub.Publish(new ViewerTableRowSelectionChangedEvent());

            SetButtonEnablement();

            if (IsContextMenuCopyVisible && IsContextMenuPasteVisible)
                SetCopyEnablement();
        }

        public void OnViewerRemoveRowsShortcutActivated(ViewerRemoveRowsShortcutActivatedEvent e)
        {
            if (_audioEditorStateService.SelectedViewerRows != null && _audioEditorStateService.SelectedViewerRows.Count > 0)
                RemoveRow();
        }

        [RelayCommand] public void RemoveRow()
        {
            var rowsToRemove = GetRowsToRemove();
            _uiCommandFactory.Create<RemoveViewerRowsCommand>(x => x.Configure(rowsToRemove)).Execute();
            SetPasteEnablement();
        }

        private void OnViewerEditRowShortcutActivated(ViewerEditRowShortcutActivatedEvent e)
        {
            if (_audioEditorStateService.SelectedViewerRows != null && _audioEditorStateService.SelectedViewerRows.Count == 1)
                EditRow();
        }

        [RelayCommand] public void EditRow()
        {
            var rowsToRemove = GetRowsToRemove();
            _uiCommandFactory.Create<EditViewerRowsCommand>(x => x.Configure(rowsToRemove)).Execute();
            SetPasteEnablement();
        }

        private List<DataRow> GetRowsToRemove()
        {
            if (_audioEditorStateService.SelectedAudioProjectExplorerNode.IsActionEvent())
                return GetRelatedActionEventRows();
            else
                return _audioEditorStateService.SelectedViewerRows;
        }

        private List<DataRow> GetRelatedActionEventRows()
        {
            var rowsToRemove = _audioEditorStateService.SelectedViewerRows;
            var actionEventsNamesWithoutSuffixes = rowsToRemove
                .Select(TableHelpers.GetActionEventNameFromRow)
                .Select(ActionEventNames.RemovePrefix)
                .ToList();

            foreach (DataRow row in Table.Rows)
            {
                var actionEventName = TableHelpers.GetActionEventNameFromRow(row);
                var actionEventWithoutActionPrefix = ActionEventNames.RemovePrefix(actionEventName);

                if (rowsToRemove.Contains(row) || !actionEventsNamesWithoutSuffixes.Contains(actionEventWithoutActionPrefix))
                    continue;

                if (ActionEventNames.IsPauseResumeStop(actionEventName))
                    rowsToRemove.Add(row);
            }

            // We put Play Action Events first so they're removed first to avoid issues with Pause / Resume / Stop
            // Action Events trying to remove target objects that the Play Action Event has already removed.
            var orderedRowsToRemove = rowsToRemove
                .OrderByDescending(row => TableHelpers.GetActionEventNameFromRow(row).StartsWith("Play_", StringComparison.Ordinal))
                .ToList();

            return orderedRowsToRemove;
        }

        private void LoadTable(AudioProjectTreeNodeType selectedNodeType)
        {
            var tableService = _tableServiceFactory.GetService(selectedNodeType);
            tableService.Load(Table);
        }

        partial void OnTableChanged(DataTable value)
        {
            if (Table != null && Table.Rows.Count > 0)
                SetPasteEnablement();
        }

        public void SetContextMenuVisible()
        {
            IsContextMenuCopyVisible = true;
            IsContextMenuPasteVisible = true;
        }

        public void SetCopyEnablement()
        {
            if (_audioEditorStateService.SelectedViewerRows != null && IsContextMenuCopyVisible)
                IsCopyEnabled = _audioEditorStateService.SelectedViewerRows.AsEnumerable().Any();
        }

        public void SetPasteEnablement()
        {
            // We only set the Context Menu visible when the selected node is a Dialogue Event so unless it is we don't proceed
            if (!IsContextMenuPasteVisible)
            {
                IsPasteEnabled = false;
                return;
            }

            if (_audioEditorStateService.CopiedViewerRows == null || _audioEditorStateService.CopiedViewerRows.Count == 0)
            {
                IsPasteEnabled = false;
                return;
            }

            // Pasting reads the audio and settings from where the rows were copied, and they can have been removed since
            if (!AreCopiedRowsInProject())
            {
                IsPasteEnabled = false;
                return;
            }

            var viewerColumns = Table.Columns
                .Cast<DataColumn>()
                .Select(column => column.ColumnName)
                .ToList();

            var firstRow = _audioEditorStateService.CopiedViewerRows[0];
            var rowColumns = firstRow.Table.Columns
                .Cast<DataColumn>()
                .Select(column => column.ColumnName)
                .ToList();

            var schemaMatches = viewerColumns.Count == rowColumns.Count && viewerColumns.All(column => rowColumns.Contains(column));
            if (!schemaMatches)
            {
                IsPasteEnabled = false;
                return;
            }

            var areAnyCopiedRowsInDataGrid = _audioEditorStateService.CopiedViewerRows
                .Any(copied => Table.AsEnumerable()
                    .Any(viewer => viewerColumns
                        .All(column => Equals(copied[column], viewer[column]))));

            var selectedAudioProjectExplorerNodeName = _audioEditorStateService.SelectedAudioProjectExplorerNode.Name;
            var dialogueEventStateGroups = _audioRepository
                .QualifiedStateGroupByStateGroupByDialogueEvent[selectedAudioProjectExplorerNodeName]
                .Select(kvp => WpfHelpers.DuplicateUnderscores(kvp.Key))
                .ToList();

            var copiedStateGroups = rowColumns;
            var areStateGroupsEqual = dialogueEventStateGroups.SequenceEqual(copiedStateGroups);
            IsPasteEnabled = areStateGroupsEqual && !areAnyCopiedRowsInDataGrid;
        }

        private bool AreCopiedRowsInProject()
        {
            var dialogueEventName = _audioEditorStateService.CopiedFromAudioProjectExplorerNode.Name;
            var dialogueEvent = _audioEditorStateService.AudioProject.GetDialogueEvent(dialogueEventName);
            return _audioEditorStateService.CopiedViewerRows
                .All(copied => dialogueEvent.GetStatePath(TableHelpers.GetStatePathNameFromRow(copied, _audioRepository, dialogueEventName)) != null);
        }

        public void SetButtonEnablement()
        {
            ResetButtonEnablement();

            if (_audioEditorStateService.SelectedViewerRows == null)
            {
                IsUpdateRowButtonEnabled = false;
                IsRemoveRowButtonEnabled = false;
            }
            else if (_audioEditorStateService.SelectedViewerRows.Count == 1)
            {
                IsUpdateRowButtonEnabled = true;
                IsRemoveRowButtonEnabled = true;
            }
            else if (_audioEditorStateService.SelectedViewerRows.Count > 1)
                IsRemoveRowButtonEnabled = true;
        }

        public void ResetButtonEnablement()
        {
            IsUpdateRowButtonEnabled = false;
            IsRemoveRowButtonEnabled = false;
        }

        public void ResetContextMenuVisibility()
        {
            IsContextMenuCopyVisible = false;
            IsContextMenuPasteVisible = false;
            IsCopyEnabled = false;
            IsPasteEnabled = false;
        }

        public void ResetTable()
        {
            // Table.Clear() only removes the rows, so we need to do Table.Columns.Clear() to clear it fully. If we don't clear the table properly
            // it leads to issues where e.g. a Dialogue Event may reference a table from a previous Dialogue Event with different State Groups.
            Table.Clear();
            Table.Columns.Clear();
            DataGridColumns.Clear();
            SelectedRows = [];
        }

        public void SetViewerLabel(string label) => ViewerLabel = $"Audio Project Viewer - {label}";

        public void ResetViewerLabel() => ViewerLabel = $"Audio Project Viewer";

        public void SetViewerVisible() => IsViewerVisible = true;

        public void ResetViewerVisibility() => IsViewerVisible = false;
    }
}
