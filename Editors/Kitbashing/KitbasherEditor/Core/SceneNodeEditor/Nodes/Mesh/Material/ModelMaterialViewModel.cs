using CommunityToolkit.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.AdvancedRmv;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Blood;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Emissive;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.MetalRough;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.SpecGloss;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Tint;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Shaders;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material
{
    public partial class WsMaterialViewModel : ObservableObject
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly SelectionManager _selectionManager;
        private readonly SceneManager _sceneManager;
        private readonly IPackFileService _packFileService;
        private readonly IScopedResourceLibrary _resourceLibrary;
        private readonly CapabilityMaterialFactory _materialFactory;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;
        private readonly IEventHub _eventHub;
        Rmv2MeshNode? _currentNode;

        [ObservableProperty] List<CapabilityMaterialsEnum> _possibleMaterialTypes;
        [ObservableProperty] CapabilityMaterialsEnum? _currentMaterialType;

        [ObservableProperty] MetalRoughViewModel? _metalRough;
        [ObservableProperty] SpecGlossViewModel? _specGloss;
        [ObservableProperty] AdvancedRmvMaterialViewModel? _advanceRvmMaterial;
        [ObservableProperty] BloodViewModel? _blood;
        [ObservableProperty] EmissiveViewModel? _emissive;

        [ObservableProperty] public partial TintViewModel? Tint { get; set; }

        public WsMaterialViewModel(IUiCommandFactory uiCommandFactory, 
            SelectionManager selectionManager, 
            SceneManager sceneManager, 
            IPackFileService packFileService, 
            IScopedResourceLibrary resourceLibrary, 
            CapabilityMaterialFactory abstractMaterialFactory, 
            IPackFileDialogs packFileDialogs,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager,
            IEventHub eventHub)
        {
            _eventHub = eventHub;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _uiCommandFactory = uiCommandFactory;
            _selectionManager = selectionManager;
            _sceneManager = sceneManager;
            _packFileService = packFileService;
            _resourceLibrary = resourceLibrary;
            _materialFactory = abstractMaterialFactory;
            _packFileDialogs = packFileDialogs;
            _possibleMaterialTypes = _materialFactory.GetPossibleMaterials();
        }
        internal void Initialize(Rmv2MeshNode node)
        {
            _currentNode = node;
            var material = _currentNode.Material;
            CurrentMaterialType = material.Type;

            MetalRough = CreateCapabilityView<MetalRoughCapability, MetalRoughViewModel>(material, (cap) => new MetalRoughViewModel(cap, _uiCommandFactory, _packFileService, _resourceLibrary, _packFileDialogs, _standardDialogs, _localizationManager));
            SpecGloss = CreateCapabilityView<SpecGlossCapability, SpecGlossViewModel>(material, (cap) => new SpecGlossViewModel(cap, _uiCommandFactory, _packFileService, _resourceLibrary, _packFileDialogs, _standardDialogs, _localizationManager));
            AdvanceRvmMaterial = CreateCapabilityView<AdvancedMaterialCapability, AdvancedRmvMaterialViewModel>(material, (cap) => new AdvancedRmvMaterialViewModel(cap, _uiCommandFactory, _packFileService, _resourceLibrary, _packFileDialogs, _standardDialogs, _localizationManager));
            Blood = CreateCapabilityView<BloodCapability, BloodViewModel>(material, (cap) => new BloodViewModel(cap, _uiCommandFactory, _packFileService, _resourceLibrary, _packFileDialogs, _standardDialogs, _localizationManager));
            Emissive = CreateCapabilityView<EmissiveCapability, EmissiveViewModel>(material, (cap) => new EmissiveViewModel(cap, _uiCommandFactory, _packFileService, _resourceLibrary, _packFileDialogs, _standardDialogs, _localizationManager));
            Tint = CreateCapabilityView<TintCapability, TintViewModel>(material, (cap) => new TintViewModel(cap));

            foreach (var panel in new ObservableObject?[] { MetalRough, SpecGloss, AdvanceRvmMaterial, Blood, Emissive, Tint })
                KitbashPanelEditWatcher.Watch(panel, () => _eventHub.Publish(new KitbashPanelEditedEvent()));
        }

        partial void OnCurrentMaterialTypeChanged(CapabilityMaterialsEnum? oldValue, CapabilityMaterialsEnum? newValue)
        {
            Guard.IsNotNull(_currentNode);
            if (oldValue == newValue || newValue == null || oldValue == null)
                return;

            var newMaterial = _materialFactory.ChangeMaterial(_currentNode.Material, newValue.Value);
            _currentNode.Material = newMaterial;
            _eventHub.Publish(new KitbashPanelEditedEvent());

            // Hack to refresh selection and re-render the UI with the new material type selected
            var oldState = _selectionManager.GetStateCopy();
            _selectionManager.CreateSelectionSate(GeometrySelectionMode.Object, null);
            _selectionManager.SetState(oldState);
        }

        TViewModel? CreateCapabilityView<T, TViewModel>(CapabilityMaterial material, Func<T, TViewModel> creator)
            where T : class, ICapability
            where TViewModel : class
        {
            var capability = material.TryGetCapability<T>();
            if (capability != null)
                return creator(capability);
            return null;
        }
    }
}
