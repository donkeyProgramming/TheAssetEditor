using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.CampaignAnimationSetEditor.Services;
using Editors.CampaignAnimationSetEditor.Views;
using Shared.ByteParsing;
using Shared.Core.Editors;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.AnimationPack;

namespace Editors.CampaignAnimationSetEditor.ViewModels
{
    public partial class CampaignAnimationSetEditorViewModel : ObservableObject, IFileEditor, ISaveAsEditor, IUndoRedoEditor
    {
        // Matches the folder this editor is registered against in CampaignAnimationSetEditorPlugin's
        // ValidForFoldersContaining(@"animations\campaign\database").
        const string CampaignBinFolder = @"animations\campaign\database\bin";

        readonly ILogger _logger = Logging.Create<CampaignAnimationSetEditorViewModel>();
        readonly IPackFileService _packFileService;
        readonly IFileSaveService _fileSaveService;
        readonly IStandardDialogs _dialogs;
        readonly UnsavedChangesGuard _unsavedChanges;
        readonly IPackFileDialogs _packFileDialogs;
        readonly CampaignAnimationSetGeneratorService _generatorService;

        [ObservableProperty] string _displayName = "Campaign Animation Set Editor";
        public PackFile CurrentFile { get; private set; } = null!;

        [ObservableProperty] bool _hasUnsavedChanges;
        [ObservableProperty] CampaignAnimationBin? _bin;
        [ObservableProperty] StatusItemViewModel? _selectedStatus;

        // Frozen locomotion/rider clips computed by GenerateFromBattleSet(), not yet written to the
        // pack. Committed alongside the .bin itself in SaveToPath() so that generating a set and
        // then never saving doesn't leave orphaned .anim files behind.
        List<CampaignAnimationSetGeneratorService.PendingAnimationWrite> _pendingAnimationWrites = [];

        /// <summary>Gates the Save/Save As toolbar buttons - there's nothing to write out until a
        /// file has been opened or a set has been generated from a battle animation set.</summary>
        public bool HasOpenFile => Bin != null;

        partial void OnBinChanged(CampaignAnimationBin? value)
        {
            OnPropertyChanged(nameof(HasOpenFile));
            SaveClickedCommand.NotifyCanExecuteChanged();
            SaveAsClickedCommand.NotifyCanExecuteChanged();
        }

        public ObservableCollection<StatusItemViewModel> Statuses { get; } = [];

        // The set as written bytes before and after each edit; the selection is the selected status's index
        readonly SnapshotEditHistory<int> _history;
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;

        public CampaignAnimationSetEditorViewModel(
            IPackFileService packFileService,
            IFileSaveService fileSaveService,
            IStandardDialogs dialogs,
            UnsavedChangesGuard unsavedChanges,
            IPackFileDialogs packFileDialogs,
            CampaignAnimationSetGeneratorService generatorService)
        {
            _packFileService = packFileService;
            _fileSaveService = fileSaveService;
            _dialogs = dialogs;
            _unsavedChanges = unsavedChanges;
            _packFileDialogs = packFileDialogs;
            _generatorService = generatorService;

            _history = new SnapshotEditHistory<int>(CaptureSnapshot, () => SelectedStatus == null ? -1 : Statuses.IndexOf(SelectedStatus), ApplySnapshot);
            _history.Changed += () =>
            {
                HasUnsavedChanges = _history.HasUnsavedChanges;
                OnPropertyChanged(nameof(CanUndo));
                OnPropertyChanged(nameof(CanRedo));
            };
        }

        byte[] CaptureSnapshot()
        {
            foreach (var status in Statuses)
                status.CommitToModel();
            Bin!.Status = Statuses.Select(x => x.Model).ToList();
            // Reference is left out: saving sets it to the file name, which is not an edit to undo
            return CampaignAnimationBinLoader.Write(Bin, "");
        }

        void ApplySnapshot(byte[] bytes, int selectedIndex)
        {
            var bin = CampaignAnimationBinLoader.Load(new ByteChunk(bytes));
            bin.Reference = Bin?.Reference!;
            Statuses.Clear();
            foreach (var status in bin.Status)
                Statuses.Add(new StatusItemViewModel(status));
            Bin = bin;
            SelectedStatus = selectedIndex >= 0 && selectedIndex < Statuses.Count ? Statuses[selectedIndex] : Statuses.FirstOrDefault();
        }

        /// <summary>Records an edit as one undo step if the set changed. The view calls it after anything that can
        /// have edited a grid cell (see EditWatcher), since the grids write straight into the entries.</summary>
        public void MaybeEdited()
        {
            if (Bin != null)
                _history.RecordChange();
        }

        [RelayCommand]
        public void Undo()
        {
            global::Shared.Ui.Common.WpfHelpers.CommitFocusedTextBox();
            MaybeEdited();
            _history.Undo();
        }

        [RelayCommand]
        public void Redo()
        {
            global::Shared.Ui.Common.WpfHelpers.CommitFocusedTextBox();
            MaybeEdited();
            _history.Redo();
        }

        public void LoadFile(PackFile file)
        {
            CampaignAnimationBin bin;
            try
            {
                bin = CampaignAnimationBinLoader.Load(file.DataSource.ReadDataAsChunk());
            }
            catch (Exception e)
            {
                throw new InvalidDataException($"This file could not be parsed as a campaign animation set: {e.Message}\n\n" +
                    "It may use an older/unsupported bin version, or contain a data type this editor does not understand.", e);
            }

            CurrentFile = file;
            DisplayName = file.Name;
            Statuses.Clear();
            foreach (var status in bin.Status)
                Statuses.Add(new StatusItemViewModel(status));

            Bin = bin;
            _pendingAnimationWrites = [];
            SelectedStatus = Statuses.FirstOrDefault();
            _history.InitializeFromCurrent();
        }

        public bool Save()
        {
            if (Bin == null)
                return false;

            // Launched blank from the Editors menu or generated fresh from a battle set, so there's no
            // path yet - fall back to the same pick-a-destination flow Save As uses. So does a file
            // that was deleted while it was open.
            var path = CurrentFile == null ? null : _packFileService.TryGetFullPath(CurrentFile);
            return path == null ? SaveAs() : SaveToPath(path);
        }

        public bool CanSaveAs => Bin != null;

        /// <summary>The destination folder is fixed (see <see cref="CampaignBinFolder"/>), so this
        /// asks only for a file name. The generic pack-browsing Save dialog can't navigate into a
        /// folder with no files in it yet, which is exactly what a first save into a fresh mod pack
        /// hits.</summary>
        public bool SaveAs()
        {
            if (Bin == null)
                return false;

            if (_packFileService.GetEditablePack() == null)
            {
                _dialogs.ShowDialogBox("No editable pack file is selected - pick one in the Pack File Explorer first.", "No editable pack");
                return false;
            }

            var initialName = !string.IsNullOrWhiteSpace(Bin.Reference) ? Bin.Reference : "new_campaign_animation_set";
            var nameViewModel = new SaveCampaignBinAsViewModel(CampaignBinFolder, initialName);
            var nameWindow = new SaveCampaignBinAsWindow { DataContext = nameViewModel };
            if (nameWindow.ShowDialog() != true || string.IsNullOrWhiteSpace(nameViewModel.FileName))
                return false;

            var fileName = Path.GetFileName(nameViewModel.FileName.Trim());
            if (!fileName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                fileName += ".bin";

            var path = $@"{CampaignBinFolder}\{fileName}";

            if (_packFileService.FindFile(path, _packFileService.GetEditablePack()) != null)
            {
                if (_dialogs.ShowYesNoBox($"'{fileName}' already exists under {CampaignBinFolder}\\. Overwrite it?", "Overwrite file?") != ShowMessageBoxResult.OK)
                    return false;
            }

            return SaveToPath(path);
        }

        bool SaveToPath(string path)
        {
            foreach (var status in Statuses)
                status.CommitToModel();
            Bin!.Status = Statuses.Select(x => x.Model).ToList();

            // Commit frozen clips from Generate() first - the entries written below reference them
            // by path. See PendingAnimationWrite for why they're held back. A Generate that was
            // undone leaves clips no entry refers to; those are not written, and kept for a redo.
            var referenced = CampaignAnimationBinLoader.ReadStringTable(CampaignAnimationBinLoader.Write(Bin, "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var pending in _pendingAnimationWrites.Where(x => referenced.Contains(x.Path)))
                _fileSaveService.Save(pending.Path, pending.Bytes, prompOnConflict: false);
            _pendingAnimationWrites.RemoveAll(x => referenced.Contains(x.Path));

            var fileNameNoExt = Path.GetFileNameWithoutExtension(path);
            Bin.Reference = fileNameNoExt;

            // Advisory only - shows a warning/error dialog but never blocks the save, matching the
            // behaviour of the XML bin editor this replaces.
            CampaignAnimationSetValidator.ValidateAnimationData(Bin, _packFileService, path);

            var bytes = CampaignAnimationBinLoader.Write(Bin, fileNameNoExt);
            var result = _fileSaveService.Save(path, bytes, prompOnConflict: false);
            if (result == null)
                return false;

            CurrentFile = result;
            DisplayName = result.Name;
            // The toolbar shows the name just given to it
            OnPropertyChanged(nameof(Bin));
            _history.MarkSaved();
            return true;
        }

        [RelayCommand(CanExecute = nameof(HasOpenFile))]
        void SaveClicked() => Save();

        [RelayCommand(CanExecute = nameof(HasOpenFile))]
        void SaveAsClicked() => SaveAs();

        [RelayCommand]
        void Open()
        {
            if (!_unsavedChanges.MayReplace(this))
                return;

            // The app's generic pack-browse dialog has no folder scoping and would list every .bin
            // in the game, so this uses its own picker pre-filtered to CampaignBinFolder.
            var pickerViewModel = new OpenCampaignBinViewModel(_packFileService, CampaignBinFolder);
            var window = new OpenCampaignBinWindow { DataContext = pickerViewModel };
            if (window.ShowDialog() != true || pickerViewModel.SelectedFile == null)
                return;

            try
            {
                LoadFile(pickerViewModel.SelectedFile.File);
            }
            catch (Exception e)
            {
                _logger.Error(e, "Opening {Name} failed", pickerViewModel.SelectedFile.File.Name);
                _dialogs.ShowExceptionWindow(e, $"{pickerViewModel.SelectedFile.File.Name} was not opened.");
            }
        }

        [RelayCommand]
        void AddStatus()
        {
            var pickerViewModel = new AddStatusViewModel(Statuses.Select(x => x.Name));
            var window = new AddStatusWindow { DataContext = pickerViewModel };
            if (window.ShowDialog() != true)
                return;

            var name = pickerViewModel.StatusName.Trim();
            if (Statuses.Any(x => x.Name == name))
            {
                _dialogs.ShowDialogBox($"A status named '{name}' already exists.", "Add status");
                return;
            }

            var vm = StatusItemViewModel.CreateNew(name);
            Statuses.Add(vm);
            SelectedStatus = vm;
            MaybeEdited();
        }

        [RelayCommand]
        void RemoveStatus(StatusItemViewModel? status)
        {
            status ??= SelectedStatus;
            if (status == null)
                return;

            if (_dialogs.ShowYesNoBox($"Remove status '{status.Name}'?", "Remove status") != ShowMessageBoxResult.OK)
                return;

            Statuses.Remove(status);
            if (SelectedStatus == status)
                SelectedStatus = Statuses.FirstOrDefault();
            MaybeEdited();
        }

        [RelayCommand]
        void GenerateFromBattleSet()
        {
            var pickerViewModel = new BattleFragmentPickerViewModel(_packFileService);
            var window = new BattleFragmentPickerWindow { DataContext = pickerViewModel };
            if (window.ShowDialog() != true || pickerViewModel.SelectedFragment == null)
                return;

            if (Statuses.Count > 0)
            {
                if (_dialogs.ShowYesNoBox("This replaces every status currently in the editor with a freshly generated set. Continue?", "Generate from battle animation set") != ShowMessageBoxResult.OK)
                    return;
            }

            // Matches vanilla's naming convention (cam_hu1_sword_and_shield for the
            // hu1_sword_and_shield battle set), and becomes the suggested Save As name since
            // SaveAs seeds itself from Bin.Reference.
            var reference = "cam_" + Path.GetFileNameWithoutExtension(pickerViewModel.SelectedFragment.FullPath);

            CampaignAnimationSetGeneratorService.GenerateResult generateResult;
            try
            {
                generateResult = _generatorService.Generate(pickerViewModel.SelectedFragment, reference, pickerViewModel.FreezeRootForRiderAnimations, pickerViewModel.ForceGroundAnimations);
            }
            catch (Exception e)
            {
                _logger.Error(e, "Failed to generate campaign animation set from battle set {Fragment}", pickerViewModel.SelectedFragment.FullPath);
                _dialogs.ShowDialogBox($"Failed to generate a campaign animation set from this battle animation set:\n{e.Message}", "Generate failed");
                return;
            }

            ShowGeneratedSet(generateResult);
        }

        internal void ShowGeneratedSet(CampaignAnimationSetGeneratorService.GenerateResult generateResult)
        {
            var hadSet = Bin != null;
            Statuses.Clear();
            foreach (var status in generateResult.Bin.Status)
                Statuses.Add(new StatusItemViewModel(status));

            Bin = generateResult.Bin;
            // Undo can bring back an earlier Generate, so its clips stay. A clip's path comes from its battle
            // animation, so two at the same path are the same clip, the newer one made from it as it is now.
            _pendingAnimationWrites = generateResult.PendingAnimationWrites.UnionBy(_pendingAnimationWrites, x => x.Path, StringComparer.OrdinalIgnoreCase).ToList();
            SelectedStatus = Statuses.FirstOrDefault();
            if (hadSet)
                MaybeEdited();
            else
            {
                // Generated into an empty editor: the generated set is where undo starts, and it is unsaved
                _history.InitializeFromCurrent();
                _history.MarkUnsaved();
            }
        }

        /// <summary>Standalone one-off conversion, independent of the open set. Formerly its own
        /// Campaign Animation Tool. Picks an .anim, zeroes animroot on every frame, and saves the
        /// result into the editable pack through the usual Save As dialog.</summary>
        [RelayCommand]
        void FreezeAnimRootInAnimation()
        {
            if (_packFileService.GetEditablePack() == null)
            {
                _dialogs.ShowDialogBox("No editable pack file is selected - pick one in the Pack File Explorer first.", "No editable pack");
                return;
            }

            var browseResult = _packFileDialogs.DisplayBrowseDialog([".anim"]);
            if (browseResult.Result == false || browseResult.File == null)
                return;

            byte[]? frozenBytes;
            try
            {
                frozenBytes = _generatorService.FreezeAnimationFile(browseResult.File);
            }
            catch (Exception e)
            {
                _logger.Error(e, "Failed to freeze animroot in {Name}", browseResult.File.Name);
                _dialogs.ShowDialogBox($"Failed to freeze animroot in this animation:\n{e.Message}", "Freeze animroot failed");
                return;
            }

            if (frozenBytes == null)
                return;

            _fileSaveService.SaveAs(".anim", frozenBytes);
        }

        public void Close()
        {
        }
    }
}
