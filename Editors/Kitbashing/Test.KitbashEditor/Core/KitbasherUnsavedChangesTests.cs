using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Core.SceneExplorer;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.MainEditable;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Sections;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.ShaderTexture;
using Test.KitbashEditor;
using Shared.Ui.BaseDialogs.MathViews;
using Editors.KitbasherEditor.Events;
using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using Editors.KitbasherEditor.UiCommands;
using GameWorld.Core.Animation;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering.Materials.Shaders;
using GameWorld.Core.SceneNodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;
using DuplicateObjectUiCommand = Editors.KitbasherEditor.UiCommands.DuplicateObjectCommand;

namespace Test.KitbashEditor.Core
{
    internal class KitbasherUnsavedChangesTests
    {
        private AssetEditorTestRunner _runner;
        private IPackFileContainer _output;

        [SetUp]
        public void SetUp()
        {
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            _runner.CreateCaContainer();
            _runner.LoadPackFile(TestFiles.KarlPackFile, false, loadAsGamePack: true);
            _output = _runner.CreateOutputPack();
        }

        [TearDown]
        public void TearDown() => _runner.Dispose();

        private KitbasherViewModel Open(string path)
        {
            var file = _runner.PackFileService.FindFile(path);
            Assert.That(file, Is.Not.Null, path);
            var editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(file!, KitbasherPlugin.KitbashEditor)!;
            var saveSettings = SaveSettings;
            saveSettings.IsUserInitialized = true;
            saveSettings.DisplayDialogOnNextSave = false;
            return editor;
        }

        private GeometrySaveSettings SaveSettings => _runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();

        private MainEditableNode Model => _runner.GetRequiredServiceInCurrentEditorScope<SceneManager>().GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!;

        // What clicking a node in the scene tree does
        private T Select<T>(KitbasherViewModel editor, ISceneNode node) where T : ISceneNodeEditor
        {
            _runner.GetRequiredServiceInCurrentEditorScope<IEventHub>().Publish(new SceneNodeSelectedEvent([node]));
            return (T)editor.SceneNodeEditor.CurrentEditor!;
        }

        // What "Make Editable" in the scene tree's right-click menu does
        private void MakeReferenceEditable(KitbasherViewModel editor)
        {
            var karl = _runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!;
            _runner.GetRequiredServiceInCurrentEditorScope<KitbashSceneCreator>().LoadReference(karl);
            var reference = _runner.GetRequiredServiceInCurrentEditorScope<SceneManager>().GetNodeByName<GroupNode>(SpecialNodes.ReferenceMeshs)!.Children[0];

            RunContextMenuItem(editor, reference, "Make Editable");
        }

        private void RunContextMenuItem(KitbasherViewModel editor, ISceneNode node, string name)
        {
            _runner.GetRequiredServiceInCurrentEditorScope<IEventHub>().Publish(new SceneNodeSelectedEvent([node]));
            editor.SceneExplorer.ContextMenu.Items.Single(x => x?.Name == name)!.Command!.Execute(null);
        }

        private void SelectInViewport(Rmv2MeshNode mesh)
        {
            var selection = new ObjectSelectionState();
            selection.ModifySelection([mesh], false);
            _runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>().SetState(selection);
        }

        // The sections are ordered by the Order of their MaterialSection attribute
        private const int MetalRoughSection = 0;
        private const int AdvancedSection = 2;
        private const int BloodSection = 3;
        private const int EmissiveSection = 5;

        // The nth editor of a kind in a section, in the order the properties are declared
        private static T Field<T>(MeshEditorViewModel panel, int sectionOrder, int index = 0) where T : FieldViewModel
            => panel.WsMaterial!.Sections.Single(x => x.Order == sectionOrder).Rows.SelectMany(x => x.Fields).OfType<T>().ElementAt(index);

        // Same, for the vector, colour and texture editors
        private static T Editor<T>(MeshEditorViewModel panel, int sectionOrder, int index = 0)
            => panel.WsMaterial!.Sections.Single(x => x.Order == sectionOrder).Rows.SelectMany(x => x.Fields).Editors<T>().ElementAt(index);

        private static readonly (string Name, Action<MeshEditorViewModel> Change)[] s_savedMeshChanges =
        [
            ("vertex type", x => x.Mesh!.VertexType = x.Mesh.VertexType == UiVertexFormat.Cinematic ? UiVertexFormat.Weighted : UiVertexFormat.Cinematic),
            ("reduce on LOD generation", x => x.Mesh!.ReduceMeshOnLodGeneration = !x.Mesh.ReduceMeshOnLodGeneration),
            ("animation matrix override", x => x.Animation!.AnimationMatrixOverride = 3),
            ("alpha", x => { var alpha = Field<BoolFieldViewModel>(x, MetalRoughSection); alpha.Value = !alpha.Value; }),
            ("blood", x => { var blood = Field<BoolFieldViewModel>(x, BloodSection); blood.Value = !blood.Value; }),
            ("blood scale", x => Editor<Vector2ViewModel>(x, BloodSection).X.TextValue = "7"),
            ("material type", x => x.WsMaterial!.CurrentMaterialType = CapabilityMaterialsEnum.MetalRoughPbr_Emissive),
        ];

        private static readonly (string Name, Action<MeshEditorViewModel> Change)[] s_previewMeshChanges =
        [
            ("pivot point", x => x.Mesh!.DrawPivotPoint = true),
            ("show texture", x => { var texture = Editor<ShaderTextureViewModel>(x, MetalRoughSection); texture.ShouldRenderTexture = !texture.ShouldRenderTexture; }),
        ];

        [Test]
        public void Showing_the_model_and_its_meshes_in_the_side_panel_isnt_a_change()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);

            Select<MainEditableNodeViewModel>(editor, Model);
            foreach (var mesh in Model.GetMeshesInLod(0, false))
                Select<MeshEditorViewModel>(editor, mesh);

            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void A_side_panel_change_that_is_saved_marks_the_tab_unsaved()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var mesh = Model.GetMeshesInLod(0, false)[0];

            foreach (var (name, change) in s_savedMeshChanges)
            {
                editor.Save();
                var sidePanel = Select<MeshEditorViewModel>(editor, mesh);
                Assert.That(editor.HasUnsavedChanges, Is.False, $"before changing the {name}");

                change(sidePanel);

                Assert.That(editor.HasUnsavedChanges, Is.True, name);
            }
        }

        [Test]
        public void An_emissive_change_marks_the_tab_unsaved()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var mesh = Model.GetMeshesInLod(0, false)[0];
            Select<MeshEditorViewModel>(editor, mesh).WsMaterial!.CurrentMaterialType = CapabilityMaterialsEnum.MetalRoughPbr_Emissive;
            editor.Save();

            var panel = Select<MeshEditorViewModel>(editor, mesh);
            // The second gradient time. Only the gradient times have an inline label
            var gradientTime = panel.WsMaterial!.Sections.Single(x => x.Order == EmissiveSection).Rows.SelectMany(x => x.Fields).OfType<FloatFieldViewModel>().Where(x => x.InlineLabel != null).ElementAt(1);
            Assert.That(editor.HasUnsavedChanges, Is.False);
            gradientTime.Value = 0.5f;
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void An_advanced_material_change_marks_the_tab_unsaved()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var mesh = Model.GetMeshesInLod(0, false)[0];
            Select<MeshEditorViewModel>(editor, mesh).WsMaterial!.CurrentMaterialType = CapabilityMaterialsEnum.SpecGlossPbr_Advanced;
            var panel = Select<MeshEditorViewModel>(editor, mesh);
            editor.HasUnsavedChanges = false;

            var useDirt = Field<BoolFieldViewModel>(panel, AdvancedSection);
            useDirt.Value = !useDirt.Value;
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Resetting_the_attachment_points_marks_the_tab_unsaved()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);

            Select<MainEditableNodeViewModel>(editor, Model).ResetAttachmentPointListCommand.Execute(null);

            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void A_side_panel_change_that_only_affects_the_preview_doesnt_mark_the_tab_unsaved()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var sidePanel = Select<MeshEditorViewModel>(editor, Model.GetMeshesInLod(0, false)[0]);

            foreach (var (name, change) in s_previewMeshChanges)
            {
                change(sidePanel);
                Assert.That(editor.HasUnsavedChanges, Is.False, name);
            }
        }

        [Test]
        public void Making_a_reference_editable_marks_the_tab_unsaved_and_importing_it_doesnt()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var meshCount = Model.GetMeshesInLod(0, false).Count;

            editor.Import(_runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!);
            Assert.That(editor.HasUnsavedChanges, Is.False, "references aren't saved");

            MakeReferenceEditable(editor);

            Assert.That(Model.GetMeshesInLod(0, false), Has.Count.GreaterThan(meshCount));
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Changing_a_reference_doesnt_mark_the_tab_unsaved_until_it_is_editable()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            editor.Import(_runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!);
            editor.Import(_runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!);
            var references = _runner.GetRequiredServiceInCurrentEditorScope<SceneManager>().GetNodeByName<GroupNode>(SpecialNodes.ReferenceMeshs)!;
            var meshes = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(references.Children[0]);

            foreach (var (name, change) in s_savedMeshChanges)
            {
                change(Select<MeshEditorViewModel>(editor, meshes[0]));
                Assert.That(editor.HasUnsavedChanges, Is.False, name);
            }

            meshes[0].IsVisible = false;
            Assert.That(editor.HasUnsavedChanges, Is.False, "hidden");

            // Selects the other meshes of the reference, which the 3D view doesn't let you do
            RunContextMenuItem(editor, meshes[0], "Invert Selection");
            _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<DuplicateObjectUiCommand>().Execute();
            Assert.That(editor.CanUndo, Is.True);
            Assert.That(editor.HasUnsavedChanges, Is.False, "duplicated");
            editor.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.False, "undone");

            RunContextMenuItem(editor, references.Children[1], "Remove");
            Assert.That(references.Children, Has.Count.EqualTo(1));
            Assert.That(editor.HasUnsavedChanges, Is.False, "removed");

            RunContextMenuItem(editor, references.Children[0], "Make Editable");
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Sorting_the_meshes_marks_the_tab_unsaved_only_when_their_order_changes()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var sort = _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<SortMeshesCommand>();
            var lod = Model.GetLodNodes()[0];
            sort.Execute();
            editor.Save();

            lod = Model.GetLodNodes()[0];
            var sorted = lod.Children.ToList();
            Assume.That(sorted, Has.Count.GreaterThan(1));
            sort.Execute();
            Assert.That(editor.HasUnsavedChanges, Is.False, "already sorted");
            Assert.That(lod.Children, Is.EqualTo(sorted));

            lod.Children.Reverse();
            sort.Execute();
            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(lod.Children.Select(x => x.Name), Is.EqualTo(sorted.Select(x => x.Name)));
        }

        [Test]
        public void Sorting_reaches_the_meshes_in_a_group()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var lod = Model.GetLodNodes()[0];
            var meshes = lod.Children.ToList();
            foreach (var mesh in meshes)
                lod.RemoveObject(mesh);
            var group = lod.AddObject(new GroupNode("group"));
            foreach (var mesh in meshes.OrderByDescending(x => x.Name))
                group.AddObject(mesh);

            _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<SortMeshesCommand>().Execute();

            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(group.Children.Select(x => x.Name), Is.Ordered);
        }

        [Test]
        public void Hiding_a_mesh_marks_the_tab_unsaved_until_it_is_shown_again_or_saved()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var mesh = Model.GetMeshesInLod(0, false)[0];

            mesh.IsVisible = false;
            Assert.That(editor.HasUnsavedChanges, Is.True);
            mesh.IsVisible = true;
            Assert.That(editor.HasUnsavedChanges, Is.False, "as it was opened");

            mesh.IsVisible = false;
            editor.Save();
            Assert.That(editor.HasUnsavedChanges, Is.False, "saved");
            mesh.IsVisible = true;
            Assert.That(editor.HasUnsavedChanges, Is.True, "the file doesn't have it");
        }

        [Test]
        public void Viewing_only_the_selection_marks_the_tab_unsaved_until_everything_is_shown_again()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            SelectInViewport(Model.GetMeshesInLod(0, false)[0]);
            Assert.That(editor.HasUnsavedChanges, Is.False, "selected");
            var viewOnlySelected = _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<ToggleViewSelectedCommand>();

            viewOnlySelected.Execute();
            Assert.That(editor.HasUnsavedChanges, Is.True, "a save would leave the others out");
            viewOnlySelected.Execute();
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Hiding_the_whole_scene_or_a_LOD_or_rebuilding_the_scene_tree_isnt_a_change()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var lods = Model.GetLodNodes();

            Model.Parent.IsVisible = false;
            Model.IsVisible = false;
            lods[0].IsVisible = false;
            lods[1].IsVisible = true;
            SceneExplorerNodeBuilder.Update([], Model.Parent, true);

            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Converting_a_face_selection_to_vertices_isnt_a_change()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var mesh = Model.GetMeshesInLod(0, false)[0];
            var faces = new FaceSelectionState { RenderObject = mesh };
            faces.ModifySelection([0], false);
            _runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>().SetState(faces);

            _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<ConvertFaceToVertexCommand>().Execute();

            Assert.That(editor.CanUndo, Is.True);
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void An_empty_tab_can_be_saved_as_once_it_has_a_model()
        {
            var editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor)!;
            Assert.That(editor.CanSaveAs, Is.False);

            MakeReferenceEditable(editor);
            Assert.That(editor.CanSaveAs, Is.True, "made from a reference");

            // What the Save As window sets
            var saveSettings = SaveSettings;
            saveSettings.IsUserInitialized = true;
            saveSettings.DisplayDialogOnNextSave = false;
            saveSettings.RefreshLodSettings();
            saveSettings.OutputName = @"models\new.rigid_model_v2";
            Assert.That(editor.Save(), Is.True);
            Assert.That(editor.CurrentFile, Is.SameAs(_runner.PackFileService.FindFile(@"models\new.rigid_model_v2", _output)));
            Assert.That(editor.CanSaveAs, Is.True, "with nothing unsaved");
        }

        [Test]
        public void Deleting_LODs_marks_the_tab_unsaved_when_there_were_any()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var deleteLods = _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<DeleteLodsCommand>();

            deleteLods.Execute();
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.HasUnsavedChanges = false;
            deleteLods.Execute();
            Assert.That(editor.HasUnsavedChanges, Is.False, "they were already gone");
        }

        [Test]
        public void Creating_a_static_mesh_marks_the_tab_unsaved()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);

            // No skeleton file is in the test pack, so the bones are left where they are
            var frame = new AnimationFrame();
            for (var i = 0; i < 256; i++)
                frame.BoneTransforms.Add(new AnimationFrame.BoneKeyFrame { BoneIndex = i, ParentBoneIndex = -1, Rotation = Quaternion.Identity, Scale = Vector3.One, WorldTransform = Matrix.Identity });
            _runner.GetRequiredServiceInCurrentEditorScope<AnimationsContainerComponent>().Get("MainPlayer")!.SetManualFrame(frame);

            SelectInViewport(Model.GetMeshesInLod(0, false)[0]);

            _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<CreateStaticMeshCommand>().Execute();

            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Undoing_back_to_the_saved_model_leaves_nothing_unsaved_unless_the_side_panel_changed_it_too()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            var meshes = Model.GetMeshesInLod(0, false);
            var commandFactory = _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>();
            void Delete(Rmv2MeshNode mesh) => commandFactory.CreateWithBuilder<DeleteObjectsCommand>().Configure(x => x.Configure([mesh])).BuildAndExecute();

            Delete(meshes[0]);
            Assert.That(editor.HasUnsavedChanges, Is.True);
            editor.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.False, "back to the opened model");

            Delete(meshes[0]);
            editor.Save();
            Delete(meshes[1]);
            editor.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.False, "back to the saved model");
            editor.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.True, "the file doesn't have the mesh this put back");

            editor.Save();
            Select<MeshEditorViewModel>(editor, meshes[1]).Mesh!.ModelName = "renamed";
            Delete(meshes[0]);
            editor.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.True, "the new name isn't saved");
        }

        [Test]
        public void Saving_moves_the_tab_to_the_saved_file()
        {
            var opened = _runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl);
            var editor = Open(TestFiles.RmvFilePathKarl);
            Assert.That(editor.CurrentFile, Is.SameAs(opened));

            editor.Save();
            var copyInProject = _runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl, _output);
            Assert.That(copyInProject, Is.Not.Null);
            Assert.That(editor.CurrentFile, Is.SameAs(copyInProject));

            SaveSettings.OutputName = @"models\other.rigid_model_v2";
            editor.Save();
            Assert.That(editor.CurrentFile, Is.SameAs(_runner.PackFileService.FindFile(@"models\other.rigid_model_v2", _output)));
            Assert.That(editor.DisplayName, Is.EqualTo("other.rigid_model_v2"));
        }

        [Test]
        public void A_tab_opened_with_a_wsmodel_stays_on_the_wsmodel()
        {
            var wsModelPath = System.IO.Path.ChangeExtension(TestFiles.RmvFilePathKarl, ".wsmodel");
            var editor = Open(TestFiles.RmvFilePathKarl);
            editor.Save();
            _runner.ServiceProvider.GetRequiredService<IEditorManager>().CloseEditor(editor);
            editor = Open(wsModelPath);

            editor.Save();
            Assert.That(editor.CurrentFile, Is.SameAs(_runner.PackFileService.FindFile(wsModelPath, _output)));

            SaveSettings.OutputName = @"models\other.rigid_model_v2";
            SaveSettings.MaterialOutputType = MaterialStrategy.None;
            editor.Save();
            Assert.That(editor.DisplayName, Is.EqualTo("other.rigid_model_v2"), "only the mesh was saved there");
        }

        [TestCase(".wsmodel", ".rigid_model_v2")]
        [TestCase(".rigid_model_v2", ".wsmodel")]
        public void Saving_only_one_file_ignores_an_existing_companion_at_the_destination(string openedExtension, string savedExtension)
        {
            const string destination = @"models\other.rigid_model_v2";
            var editor = Open(TestFiles.RmvFilePathKarl);
            Assert.That(editor.Save(), Is.True);
            SaveSettings.OutputName = destination;
            Assert.That(editor.Save(), Is.True);
            _runner.ServiceProvider.GetRequiredService<IEditorManager>().CloseEditor(editor);

            editor = Open(System.IO.Path.ChangeExtension(TestFiles.RmvFilePathKarl, openedExtension));
            SaveSettings.OutputName = destination;
            if (savedExtension == ".wsmodel")
                SaveSettings.GeometryOutputType = GeometryStrategy.None;
            else
                SaveSettings.MaterialOutputType = MaterialStrategy.None;

            Assert.That(editor.Save(), Is.True);
            var savedPath = System.IO.Path.ChangeExtension(destination, savedExtension);
            Assert.That(editor.CurrentFile, Is.SameAs(_runner.PackFileService.FindFile(savedPath, _output)));
        }

        // Saving either writes both
        [Test]
        public void Saving_a_model_reloads_the_tab_with_its_wsmodel()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            editor.Save();
            var wsModelTab = Open(System.IO.Path.ChangeExtension(TestFiles.RmvFilePathKarl, ".wsmodel"));
            var editors = _runner.ServiceProvider.GetRequiredService<IEditorManager>().GetAllEditors();
            Assert.That(editors, Is.EqualTo(new IEditor[] { editor, wsModelTab }));

            _runner.ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<EditorSaveService>().Save(editor);

            Assert.That(editors, Has.Count.EqualTo(2));
            Assert.That(editors[0], Is.SameAs(editor));
            Assert.That(editors[1], Is.Not.SameAs(wsModelTab));
            Assert.That(((KitbasherViewModel)editors[1]).CurrentFile, Is.SameAs(wsModelTab.CurrentFile));
        }

        [Test]
        public void Saving_after_the_open_file_was_renamed_or_moved_saves_to_where_it_is_now()
        {
            var editor = Open(TestFiles.RmvFilePathKarl);
            editor.Save();
            var openFile = editor.CurrentFile;
            var packFileService = _runner.PackFileService;

            void AssertSavesInPlace(string change)
            {
                editor.Save();
                Assert.That(editor.CurrentFile, Is.SameAs(openFile), change);
                Assert.That(_output.GetAllFiles().Keys.Count(x => x.EndsWith(".rigid_model_v2")), Is.EqualTo(1), change);
            }

            packFileService.RenameFile(_output, openFile, "renamed.rigid_model_v2");
            AssertSavesInPlace("renamed the file");
            Assert.That(editor.DisplayName, Is.EqualTo("renamed.rigid_model_v2"));

            packFileService.RenameDirectory(_output, System.IO.Path.GetDirectoryName(packFileService.GetFullPath(openFile))!, "other_folder");
            AssertSavesInPlace("renamed its folder");

            packFileService.MoveFile(_output, openFile, "models");
            AssertSavesInPlace("moved the file");
            Assert.That(packFileService.GetFullPath(openFile), Is.EqualTo(@"models\renamed.rigid_model_v2"));
        }

        [Test]
        public void Opening_a_model_uses_an_empty_tab()
        {
            var karl = _runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!;
            var editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor)!;

            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(karl);

            Assert.That(_runner.ServiceProvider.GetRequiredService<IEditorManager>().GetAllEditors(), Has.Count.EqualTo(1));
            Assert.That(editor.CurrentFile, Is.SameAs(karl));
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Opening_a_model_never_replaces_one_made_from_a_reference()
        {
            var karl = _runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!;
            var editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor)!;
            MakeReferenceEditable(editor);
            var meshes = Model.GetMeshesInLod(0, false);

            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(karl);

            Assert.That(_runner.ServiceProvider.GetRequiredService<IEditorManager>().GetAllEditors(), Has.Count.EqualTo(2));
            Assert.That(editor.CurrentFile, Is.Null);
            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(Model.GetMeshesInLod(0, false), Is.EqualTo(meshes));
        }

        [Test]
        public void A_file_that_cant_be_loaded_leaves_an_empty_tab_empty()
        {
            var editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor)!;
            var broken = PackFile.CreateFromBytes("broken.rigid_model_v2", [1, 2, 3]);
            _runner.PackFileService.AddFilesToPack(_output, [new NewPackFileEntry("models", broken)]);

            Assert.That(() => editor.LoadFile(broken), Throws.Exception);

            Assert.That(editor.CurrentFile, Is.Null);
        }
    }
}
