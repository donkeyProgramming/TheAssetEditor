using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.KitbasherEditor.Core.RootScene;
using Editors.KitbasherEditor.Events;
using Editors.KitbasherEditor.UiCommands;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Shared.Core.Events;
using Shared.Core.Services;
using Shared.GameFormats.RigidModel.Types;
using Shared.Ui.Common.DataTemplates;
using static Shared.Ui.BaseDialogs.FilterDialog.FilterUserControl;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.MainEditable
{

    public partial class AttachmentPoint : ObservableObject
    {
        [ObservableProperty] public partial int BoneIndex { get; set; }
        [ObservableProperty] public partial string Name { get; set; }
        [ObservableProperty] public partial bool IsIdentiy { get; set; }
    }

    public partial class MainEditableNodeViewModel : ObservableObject, ISceneNodeEditor, IViewProvider<MainEditableNodeView>
    {
        static public OnSeachDelegate FilterByFullPath { get { return (item, expression) => { return expression.Match(item.ToString()).Success; }; } }

        private readonly KitbasherRootScene _kitbasherRootScene;
        private readonly ISkeletonAnimationLookUpHelper _skeletonAnimationLookUpHelper;
        private readonly RenderEngineComponent _renderEngineComponent;
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly IEventHub _eventHub;

        MainEditableNode? _mainNode;

        [ObservableProperty] public partial ObservableCollection<string> SkeletonNameList { get; set; }
        [ObservableProperty] public partial ObservableCollection<AttachmentPoint> AttachmentPointList { get; set; } = [];
        [ObservableProperty] public partial string? SkeletonName { get; set; }

        public MainEditableNodeViewModel(KitbasherRootScene kitbasherRootScene,
            ISkeletonAnimationLookUpHelper skeletonAnimationLookUpHelper,
            RenderEngineComponent renderEngineComponent, 
            IUiCommandFactory uiCommandFactory,
            IStandardDialogs standardDialogs,
            IEventHub eventHub)
        {
            _kitbasherRootScene = kitbasherRootScene;
            _skeletonAnimationLookUpHelper = skeletonAnimationLookUpHelper;
            _renderEngineComponent = renderEngineComponent;
            _uiCommandFactory = uiCommandFactory;
            _standardDialogs = standardDialogs;
            _eventHub = eventHub;
            SkeletonNameList = _skeletonAnimationLookUpHelper.GetAllSkeletonFileNames();
     
        }

        static private ObservableCollection<AttachmentPoint> CreateAttachmentPointList(List<RmvAttachmentPoint> attachmentPoints)
        { 
            var output = new ObservableCollection<AttachmentPoint>();
            foreach (var attachmentPoint in attachmentPoints)
            {
                var name = attachmentPoint.Name;
                var newAttachmentPoint = new AttachmentPoint()
                {
                    BoneIndex = attachmentPoint.BoneIndex,
                    Name = name,
                    IsIdentiy = attachmentPoint.Matrix.IsIdentity()
                };
                output.Add(newAttachmentPoint);
            }

            return output;
        }

        [RelayCommand]
        private void ResetAttachmentPointList()
        {
            if (_mainNode != null)
            {
                _mainNode.SetAttachmentPoints([], true);
                AttachmentPointList = CreateAttachmentPointList(_mainNode.AttachmentPoints);
                _eventHub.Publish(new KitbashPanelEditedEvent(_mainNode));
            }
        }

        partial void OnSkeletonNameChanged(string? oldValue, string? newValue)
        {
            var cleanSkeletonName = "";
            if (!string.IsNullOrWhiteSpace(newValue))
                cleanSkeletonName = Path.GetFileNameWithoutExtension(newValue);

            // Showing the model sets the skeleton it already has
            var previousSkeletonName = _kitbasherRootScene.Skeleton?.SkeletonName;
            _kitbasherRootScene.SetSkeletonFromName(cleanSkeletonName);
            if (_kitbasherRootScene.Skeleton?.SkeletonName != previousSkeletonName)
                _eventHub.Publish(new KitbashPanelEditedEvent(_mainNode));

            // Changing the skeleton can cause the current attachment points to be invalid. 
            // If we change skeleton, reset the list
            if (oldValue != null && oldValue != newValue)
                ResetAttachmentPointList();
        }

        public void Initialize(ISceneNode node)
        {
            if (node is MainEditableNode mainEditableNode)
            {
                _mainNode = mainEditableNode;
                if (_mainNode.SkeletonNode != null && _mainNode.SkeletonNode.Skeleton != null)
                    SkeletonName = SkeletonNameList.FirstOrDefault(x => Path.GetFileNameWithoutExtension(x).ToLower() == _mainNode.SkeletonNode.Skeleton.SkeletonName.ToLower());

                AttachmentPointList = CreateAttachmentPointList(_mainNode.AttachmentPoints);
            }
            else
            {
                throw new Exception($"{node} is not of type {nameof(MainEditableNode)}");
            }
        }

        public void CopyTexturesToOutputPack() => _uiCommandFactory.Create<CopyTexturesToPackCommand>(x => x.Configure(_mainNode)).Execute();
        public void Dispose() { }
    }
}
