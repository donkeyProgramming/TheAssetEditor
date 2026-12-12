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
        private readonly LodSettingsFileService _lodSettingsFileService;
        private GeometrySaveSettings? _saveSettings;

        [ObservableProperty] ObservableCollection<LodGroupNodeViewModel> _lodNodes = [];
        [ObservableProperty] List<ComboBoxItem<GeometryStrategy>> _meshStrategies;
        [ObservableProperty] List<ComboBoxItem<MaterialStrategy>> _wsStrategies;
        [ObservableProperty] List<ComboBoxItem<LodStrategy>> _lodStrategies;
        [ObservableProperty] List<int> _possibleLodNumbers  = [1,2,3,4,5];

        [ObservableProperty] string _outputPath;
        [ObservableProperty] ComboBoxItem<GeometryStrategy> _selectedMeshStrategy;
        [ObservableProperty] ComboBoxItem<MaterialStrategy> _selectedWsModelStrategy;
        [ObservableProperty] ComboBoxItem<LodStrategy> _selectedLodStrategy;
        [ObservableProperty] bool _onlySaveVisible = false;
        [ObservableProperty] bool _displayDialogOnNextSave = true;
        [ObservableProperty] bool _regenerateMaterials = false;
        [ObservableProperty] int _numberOfLodsToGenerate;

        public SaveDialogViewModel(SceneManager sceneManager, SaveService saveService, IPackFileService pfs, IPackFileDialogs packFileDialogs,
            KitbashSettings kitbashSettings, ApplicationSettingsService applicationSettingsService, LodSettingsFileService lodSettingsFileService)
        {
            _lodSettingsFileService = lodSettingsFileService;
            _kitbashSettings = kitbashSettings;
            _applicationSettingsService = applicationSettingsService;
            _sceneManager = sceneManager;
            _saveService = saveService;
            _pfs = pfs;
            _packFileDialogs = packFileDialogs;
            MeshStrategies = _saveService.GetGeometryStrategies().Select(x => new ComboBoxItem<GeometryStrategy>(x.StrategyId, x.Name, x.Description)).ToList();
            WsStrategies = _saveService.GetMaterialStrategies().Select(x => new ComboBoxItem<MaterialStrategy>(x.StrategyId, x.Name, x.Description)).ToList();
            LodStrategies = _saveService.GetLodStrategies().Select(x => new ComboBoxItem<LodStrategy>(x.StrategyId, x.Name, x.Description)).ToList();

            OutputPath = "";
            SelectedMeshStrategy = MeshStrategies.First();
            SelectedWsModelStrategy = WsStrategies.First();
            SelectedLodStrategy = LodStrategies.First();
        }

        internal void Initialize(GeometrySaveSettings saveSettings)
        {
            _saveSettings = saveSettings;
            _saveSettings.IsUserInitialized = true;

            OutputPath = _saveSettings.OutputName;
            SelectedMeshStrategy= MeshStrategies.First(x => x.Value == _saveSettings.GeometryOutputType);
            SelectedWsModelStrategy= WsStrategies.First(x => x.Value == _saveSettings.MaterialOutputType);
            SelectedLodStrategy = LodStrategies.First(x => x.Value == _saveSettings.LodGenerationMethod);
            OnlySaveVisible = _saveSettings.OnlySaveVisible;
            DisplayDialogOnNextSave = _saveSettings.DisplayDialogOnNextSave;
            RegenerateMaterials = _saveSettings.RegenerateMaterials;
            NumberOfLodsToGenerate = _saveSettings.NumberOfLodsToGenerate;

            BuildLodOverview(_saveSettings);
        }

        bool _isLoadingLodSettings;

        partial void OnNumberOfLodsToGenerateChanged(int value) 
        {
            if (_isLoadingLodSettings)
                return;
            Guard.IsNotNull(_saveSettings);
            _saveSettings.NumberOfLodsToGenerate = value;
            _saveSettings.RefreshLodSettings();
            BuildLodOverview(_saveSettings);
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
                LodNodes.Add(new LodGroupNodeViewModel(lodNode, i, saveSettings));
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
            _kitbashSettings.RememberDefaults(_saveSettings, _applicationSettingsService.CurrentSettings.CurrentGame);
            _applicationSettingsService.Save();
        }

        [RelayCommand]
        void SaveLodSettings()
        {
            Guard.IsNotNull(_saveSettings);
            _saveSettings.LodGenerationMethod = SelectedLodStrategy.Value;
            _lodSettingsFileService.Save(_saveSettings);
        }

        [RelayCommand]
        void LoadLodSettings()
        {
            Guard.IsNotNull(_saveSettings);
            if (_lodSettingsFileService.Load(_saveSettings) == false)
                return;

            // The file's values are in the settings already; don't let the count change regenerate the defaults
            _isLoadingLodSettings = true;
            NumberOfLodsToGenerate = _saveSettings.NumberOfLodsToGenerate;
            _isLoadingLodSettings = false;
            SelectedLodStrategy = LodStrategies.FirstOrDefault(x => x.Value == _saveSettings.LodGenerationMethod) ?? SelectedLodStrategy;
            BuildLodOverview(_saveSettings);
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
