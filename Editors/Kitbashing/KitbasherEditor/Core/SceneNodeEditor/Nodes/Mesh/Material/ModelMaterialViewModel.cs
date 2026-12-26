using CommunityToolkit.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Sections;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials;
using GameWorld.Core.Rendering.Materials.Shaders;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material
{
    public partial class WsMaterialViewModel : ObservableObject
    {
        private readonly SelectionManager _selectionManager;
        private readonly CapabilityMaterialFactory _materialFactory;
        private readonly CapabilitySectionFactory _sectionFactory;
        private readonly IEventHub _eventHub;
        Rmv2MeshNode? _currentNode;

        [ObservableProperty] List<CapabilityMaterialsEnum> _possibleMaterialTypes;
        [ObservableProperty] CapabilityMaterialsEnum? _currentMaterialType;

        /// <summary>One editor for each capability of the material that can be edited, in display order.</summary>
        [ObservableProperty] List<CapabilitySectionViewModel> _sections = [];

        public WsMaterialViewModel(
            SelectionManager selectionManager,
            CapabilityMaterialFactory abstractMaterialFactory,
            CapabilitySectionFactory sectionFactory,
            IEventHub eventHub)
        {
            _selectionManager = selectionManager;
            _materialFactory = abstractMaterialFactory;
            _sectionFactory = sectionFactory;
            _eventHub = eventHub;
            _possibleMaterialTypes = _materialFactory.GetPossibleMaterials();
        }

        internal void Initialize(Rmv2MeshNode node)
        {
            _currentNode = node;
            var material = _currentNode.Material;
            CurrentMaterialType = material.Type;

            Sections = material.Capabilities
                .Select(x => _sectionFactory.Create(x, node))
                .OfType<CapabilitySectionViewModel>()
                .OrderBy(x => x.Order)
                .ToList();
        }

        partial void OnCurrentMaterialTypeChanged(CapabilityMaterialsEnum? oldValue, CapabilityMaterialsEnum? newValue)
        {
            Guard.IsNotNull(_currentNode);
            if (oldValue == newValue || newValue == null || oldValue == null)
                return;

            var newMaterial = _materialFactory.ChangeMaterial(_currentNode.Material, newValue.Value);
            _currentNode.Material = newMaterial;
            _eventHub.Publish(new KitbashPanelEditedEvent(_currentNode));

            // Hack to refresh selection and re-render the UI with the new material type selected
            var oldState = _selectionManager.GetStateCopy();
            _selectionManager.CreateSelectionSate(GeometrySelectionMode.Object, null);
            _selectionManager.SetState(oldState);
        }
    }
}
