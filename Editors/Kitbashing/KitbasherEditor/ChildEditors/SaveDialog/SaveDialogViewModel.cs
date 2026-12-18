using System.Collections.ObjectModel;
using CommunityToolkit.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Editors.KitbasherEditor.ChildEditors.SaveDialog
{
    public partial class SaveDialogViewModel : ObservableObject 
    {
        private readonly SceneManager _sceneManager;
        private readonly SaveService _saveService;
        private readonly IPackFileService _pfs;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly KitbashSettings _kitbashSettings;
        private readonly ApplicationSettingsService _applicationSettingsService;
        private readonly LocalizationManager _localizationManager;
        private GeometrySaveSettings? _saveSettings;

        [ObservableProperty] ObservableCollection<LodGroupNodeViewModel> _lodNodes = [];
        [ObservableProperty] List<ComboBoxItem<GeometryStrategy>> _meshStrategies;
        [ObservableProperty] List<ComboBoxItem<MaterialStrategy>> _wsStrategies;
        [ObservableProperty] List<ComboBoxItem<LodStrategy>> _lodStrategies;
        [ObservableProperty] List<int> _possibleLodNumbers  = [1,2,3,4,5];

        [ObservableProperty] string _outputPath;
        [ObservableProperty][NotifyPropertyChangedFor(nameof(CanSave), nameof(CantSaveToolTip))] ComboBoxItem<GeometryStrategy> _selectedMeshStrategy;
        [ObservableProperty][NotifyPropertyChangedFor(nameof(CanSave), nameof(CantSaveToolTip))] ComboBoxItem<MaterialStrategy> _selectedWsModelStrategy;
        [ObservableProperty] ComboBoxItem<LodStrategy> _selectedLodStrategy;
        [ObservableProperty] bool _onlySaveVisible = false;
        [ObservableProperty] bool _displayDialogOnNextSave = true;
        [ObservableProperty] bool _regenerateMaterials = false;
        [ObservableProperty] int _numberOfLodsToGenerate;

        public bool CanSave => SelectedMeshStrategy?.Value != GeometryStrategy.None || SelectedWsModelStrategy?.Value != MaterialStrategy.None;
        public string? CantSaveToolTip => CanSave ? null : _localizationManager.Get("KitbasherTool.NoOutputFormat");

        public SaveDialogViewModel(SceneManager sceneManager, SaveService saveService, IPackFileService pfs, IPackFileDialogs packFileDialogs,
            KitbashSettings kitbashSettings, ApplicationSettingsService applicationSettingsService, LocalizationManager localizationManager)
        {
            _sceneManager = sceneManager;
            _saveService = saveService;
            _pfs = pfs;
            _packFileDialogs = packFileDialogs;
            _kitbashSettings = kitbashSettings;
            _applicationSettingsService = applicationSettingsService;
            _localizationManager = localizationManager;
            MeshStrategies = _saveService.GetGeometryStrategies().Select(x => new ComboBoxItem<GeometryStrategy>(x.StrategyId, x.Name, x.Description)).ToList();
            WsStrategies = _saveService.GetMaterialStrategies().Select(x => new ComboBoxItem<MaterialStrategy>(x.StrategyId, x.Name, x.Description)).ToList();
            LodStrategies = _saveService.GetLodStrategies().Select(x => new ComboBoxItem<LodStrategy>(x.StrategyId, x.Name, x.Description)).ToList();

            OutputPath = "";
            SelectedMeshStrategy = MeshStrategies.First();
            SelectedWsModelStrategy = WsStrategies.First();
            SelectedLodStrategy = LodStrategies.First();
        }

        // Showing the settings' LOD count isn't a change of count, which would regenerate the LOD values
        bool _isShowingSettings;

        // True after Revert to defaults until the grid is edited: saving then doesn't remember the defaults as the LOD setup
        bool _lodSetupIsDefaults;

        public void Initialize(GeometrySaveSettings saveSettings)
        {
            _saveSettings = saveSettings;
            _saveSettings.IsUserInitialized = true;
            // A tab with no model has no LOD values yet
            if (_saveSettings.LodSettingsPerLod.Count < _saveSettings.NumberOfLodsToGenerate)
                _saveSettings.RefreshLodSettings();

            OutputPath = _saveSettings.OutputName;
            SelectedMeshStrategy= MeshStrategies.First(x => x.Value == _saveSettings.GeometryOutputType);
            SelectedWsModelStrategy= WsStrategies.First(x => x.Value == _saveSettings.MaterialOutputType);
            _isShowingSettings = true;
            SelectedLodStrategy = LodStrategies.First(x => x.Value == _saveSettings.LodGenerationMethod);
            _isShowingSettings = false;
            OnlySaveVisible = _saveSettings.OnlySaveVisible;
            DisplayDialogOnNextSave = _saveSettings.DisplayDialogOnNextSave;
            RegenerateMaterials = _saveSettings.RegenerateMaterials;
            ShowLodSettings(_saveSettings);
        }

        partial void OnNumberOfLodsToGenerateChanged(int value) 
        {
            if (_isShowingSettings)
                return;
            Guard.IsNotNull(_saveSettings);
            _lodSetupIsDefaults = false;
            _saveSettings.NumberOfLodsToGenerate = value;
            _saveSettings.RefreshLodSettings();
            BuildLodOverview(_saveSettings);
        }

        // The model's LODs are kept, so the grid has to show as many
        partial void OnSelectedLodStrategyChanged(ComboBoxItem<LodStrategy> value)
        {
            if (_saveSettings == null || _isShowingSettings || value.Value != LodStrategy.NoLodGeneration)
                return;
            var lodCount = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel).GetLodNodes().Count;
            if (lodCount == 0)
                return;

            _saveSettings.MatchLodCount(lodCount);
            ShowLodSettings(_saveSettings);
        }

        void ShowLodSettings(GeometrySaveSettings saveSettings)
        {
            _isShowingSettings = true;
            NumberOfLodsToGenerate = saveSettings.NumberOfLodsToGenerate;
            _isShowingSettings = false;
            BuildLodOverview(saveSettings);
        }

        void BuildLodOverview(GeometrySaveSettings saveSettings)
        {
            LodNodes.Clear();
            var lodNodesInModel = _sceneManager
                .GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)
                .GetLodNodes();

            for (var i = 0; i < saveSettings.NumberOfLodsToGenerate; i++)
            {
                Rmv2LodNode? lodNode = null;
                if(i < lodNodesInModel.Count)
                    lodNode = lodNodesInModel[i];
                var lodNodeViewModel = new LodGroupNodeViewModel(lodNode, i, saveSettings);
                lodNodeViewModel.PropertyChanged += (_, _) => _lodSetupIsDefaults = false;
                LodNodes.Add(lodNodeViewModel);
            }
        }
      
        public void ApplySettings()
        {
            Guard.IsNotNull(_saveSettings);
            _saveSettings.OutputName = OutputPath;
            _saveSettings.OnlySaveVisible = OnlySaveVisible;
            _saveSettings.DisplayDialogOnNextSave = DisplayDialogOnNextSave;
            _saveSettings.RegenerateMaterials = RegenerateMaterials;
            _saveSettings.GeometryOutputType = SelectedMeshStrategy.Value;
            _saveSettings.MaterialOutputType = SelectedWsModelStrategy.Value;
            _saveSettings.LodGenerationMethod = SelectedLodStrategy.Value;
            _saveSettings.NumberOfLodsToGenerate = NumberOfLodsToGenerate;

            // The defaults for the next model saved for this game
            var game = _applicationSettingsService.CurrentSettings.CurrentGame;
            _kitbashSettings.RememberDefaults(_saveSettings, game);
            // With the model's LODs kept, the grid is that model's own and no setup for the next one
            if (_lodSetupIsDefaults == false && _saveSettings.LodGenerationMethod != LodStrategy.NoLodGeneration)
                _kitbashSettings.RememberLodSetup(_saveSettings, game);
            _applicationSettingsService.Save();
        }

        // Back to the LOD values the dialog has with nothing remembered, and nothing remembered from now on
        [RelayCommand]
        void RevertLodSettingsToDefaults()
        {
            Guard.IsNotNull(_saveSettings);
            _kitbashSettings.ForgetLodSetup(_applicationSettingsService.CurrentSettings.CurrentGame);
            _applicationSettingsService.Save();

            _saveSettings.ResetLodSettingsToDefaults();
            ShowLodSettings(_saveSettings);
            _lodSetupIsDefaults = true;
        }

        [RelayCommand]
        void HandleBrowseLocation()
        {
            var dialogResult = _packFileDialogs.DisplaySaveDialog(_pfs, [".rigid_model_v2"]);
            if (dialogResult.Result == true)
                OutputPath = dialogResult.SelectedFilePath!;
        }
    }
}
