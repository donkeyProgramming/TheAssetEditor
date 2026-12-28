using Editors.KitbasherEditor.ChildEditors.MeshFitter;
using Editors.KitbasherEditor.ChildEditors.PhotoStudio;
using Editors.KitbasherEditor.ChildEditors.PinTool;
using Editors.KitbasherEditor.ChildEditors.PinTool.Commands;
using Editors.KitbasherEditor.ChildEditors.PinTool.Presentation;
using Editors.KitbasherEditor.ChildEditors.ReRiggingTool;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.ChildEditors.VertexDebugger;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Core.Animation;
using Editors.KitbasherEditor.Core.MenuBarViews;
using Editors.KitbasherEditor.Core.MenuSystem;
using Editors.KitbasherEditor.Core.RootScene;
using Editors.KitbasherEditor.Core.SceneExplorer;
using Editors.KitbasherEditor.Core.SceneNodeEditor;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Group;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.MainEditable;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Animation;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Geometry;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Sections;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Weighted;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Skeleton;
using Editors.KitbasherEditor.Events.Handlers;
using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry.Strategies;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Lod.Strategies;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using Editors.KitbasherEditor.Services.SceneSaving.Material.Strategies;
using Editors.KitbasherEditor.UiCommands;
using Editors.KitbasherEditor.UvEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Editors;
using Shared.Core.Plugins;

[assembly: AssetEditorPlugin(typeof(Editors.KitbasherEditor.KitbasherPlugin))]

namespace Editors.KitbasherEditor
{
    public class KitbasherPlugin : AssetEditorPlugin
    {
        public static readonly EditorId KitbashEditor = new("Kitbash_Editor");

        public override PluginInfo Info => new("kitbash", "Kitbash Tool");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddUvEditor();
            serviceCollection.AddScoped<IKitbashMeshEditService, KitbashMeshEditService>();
            serviceCollection.AddScoped<KitbashToolLock>();
            serviceCollection.AddScoped<IKitbashToolLock>(x => x.GetRequiredService<KitbashToolLock>());

            // Node views
            serviceCollection.AddTransient<MainEditableNodeViewModel>();
            serviceCollection.AddTransient<MeshEditorViewModel>();
            serviceCollection.AddTransient<SkeletonSceneNodeViewModel>();
            serviceCollection.AddTransient<GroupNodeViewModel>();

            // Creators
            serviceCollection.AddScoped<KitbashSceneCreator>();

            // View models 
            serviceCollection.AddScoped<KitbasherView>();
            serviceCollection.AddScoped<KitbasherViewModel>();
            serviceCollection.AddScoped<SceneExplorerViewModel>();
            serviceCollection.AddTransient<SceneExplorerContextMenuHandler>();
            serviceCollection.AddScoped<AnimationControllerViewModel>();

            // View models - scene node editors
            serviceCollection.AddTransient<SceneNodeEditorViewModel>();
            serviceCollection.AddTransient<MeshViewModel>();
            serviceCollection.AddTransient<AnimationViewModel>();
            serviceCollection.AddTransient<WeightedMaterialViewModel>();
            serviceCollection.AddTransient<WsMaterialViewModel>();
            serviceCollection.AddTransient<CapabilitySectionFactory>();

            // Commands
            serviceCollection.AddTransient<AssignMaterialFromOtherMeshCommand>();
            serviceCollection.AddTransient<SetPivotPointCommand>();
            serviceCollection.AddTransient<ConstructPrimitiveCommand>();
            serviceCollection.AddTransient<PrimitiveConstructor>();
            
            // Mesh editing
            serviceCollection.AddScoped<FaceEditor>();
            serviceCollection.AddScoped<ObjectEditor>();
            serviceCollection.AddScoped<ViewOnlySelectedService>();
            serviceCollection.AddTransient<ConvertFacesToVertexSelectionCommand>();
            serviceCollection.AddTransient<DuplicateFacesCommand>();
            serviceCollection.AddTransient<DeleteFaceCommand>();
            serviceCollection.AddTransient<DeleteObjectsCommand>();
            serviceCollection.AddTransient<Commands.ReduceMeshCommand>();
            serviceCollection.AddTransient<CombineMeshCommand>();
            serviceCollection.AddTransient<CreateAnimatedMeshPoseCommand>();
            serviceCollection.AddTransient<DivideObjectIntoSubmeshesCommand>();
            serviceCollection.AddTransient<Commands.DuplicateObjectCommand>();
            serviceCollection.AddTransient<AddObjectsToGroupCommand>();
            serviceCollection.AddTransient<UnGroupObjectsCommand>();
            serviceCollection.AddTransient<GroupObjectsCommand>();

            // Saving
            serviceCollection.AddScoped<GeometrySaveSettings>();
            serviceCollection.AddTransient<WsModelGeneratorService>();
            serviceCollection.AddScoped<SaveService>();
            serviceCollection.AddScoped<NodeToRmvSaveHelper>();

            serviceCollection.AddScoped<GeometryStrategyProvider>();
            serviceCollection.AddScoped<IGeometryStrategy, NoMeshStrategy>();
            serviceCollection.AddScoped<IGeometryStrategy, Rmw6Strategy>();
            serviceCollection.AddScoped<IGeometryStrategy, Rmw7Strategy>();
            serviceCollection.AddScoped<IGeometryStrategy, Rmw8Strategy>();

            serviceCollection.AddScoped<LodStrategyProvider>();
            serviceCollection.AddScoped<ILodGenerationStrategy, AssetEditorLodGeneration>();
            serviceCollection.AddScoped<ILodGenerationStrategy, Lod0ForAllLodGeneration>();
            serviceCollection.AddScoped<ILodGenerationStrategy, NoLodGeneration>();

            serviceCollection.AddScoped<MaterialStrategyProvider>();
            serviceCollection.AddScoped<IMaterialStrategy, Warhammer3WsModelStrategy>();
            serviceCollection.AddScoped<IMaterialStrategy, Warhammer2WsModelStrategy>();
            serviceCollection.AddScoped<IMaterialStrategy, PharaohWsModelStrategy>();
            serviceCollection.AddScoped<IMaterialStrategy, NoWsModelStrategy>();

            // Mesh fitter
            RegisterWindow<MeshFitterWindow>(serviceCollection);
            serviceCollection.AddTransient<MeshFitterViewModel>();

            // Re-Rigging
            serviceCollection.AddTransient<ReRiggingViewModel>();
            RegisterWindow<ReRiggingWindow>(serviceCollection);
            
            // Vertex debugger
            serviceCollection.AddScoped<VertexDebuggerViewModel>();
            RegisterWindow<VertexDebuggerWindow>(serviceCollection);

            // Pin tool
            serviceCollection.AddTransient<PinToolViewModel>();
            RegisterWindow<PinToolWindow>(serviceCollection);
            serviceCollection.AddTransient<PinMeshToVertexCommand>();
            serviceCollection.AddTransient<SkinWrapRiggingCommand>();

            // PhotoStudio
            serviceCollection.AddScoped<PhotoStudioViewModel>();
            RegisterWindow<PhotoStudioWindow>(serviceCollection);

            // Save dialog
            serviceCollection.AddTransient<SaveDialogViewModel>();
            RegisterWindow<SaveDialogWindow>(serviceCollection);

            // Menubar 
            serviceCollection.AddScoped<TransformToolViewModel>();
            serviceCollection.AddScoped<MenuBarViewModel>();
            serviceCollection.AddScoped<MenuItemVisibilityRuleEngine>();

            // Misc
      
            serviceCollection.AddScoped<KitbashViewDropHandler>();
            serviceCollection.AddScoped<KitbasherRootScene>();

            // Event handlers
            serviceCollection.AddScoped<SkeletonChangedHandler>();

            // Commands
            RegisterAllAsOriginalType<ITransientKitbasherUiCommand>(serviceCollection, ServiceLifetime.Transient);
            RegisterAllAsOriginalType<IScopedKitbasherUiCommand>(serviceCollection, ServiceLifetime.Scoped);
            serviceCollection.AddTransient<CopyTexturesToPackCommand>();
            serviceCollection.AddTransient<ImportReferenceMeshCommand>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);

            // Commands
            serviceCollection.AddTransient<RemapBoneIndexesCommand>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar.AddSettings<KitbashSettings>();

            registrar
                .AddEditor<KitbasherViewModel, KitbasherView>(KitbashEditor, "Kitbash Tool")
                .AddGameComponent<KitbashInteractionHost>()
                .AddToEditorsMenu(EditorsMenuSection.Top)
                .AddExtension(".rigid_model_v2", EditorPriority.High)
                .AddExtension(".variantmeshdefinition", EditorPriority.Default)
                .AddExtension(".wsmodel", EditorPriority.High);
        }
    }
}
