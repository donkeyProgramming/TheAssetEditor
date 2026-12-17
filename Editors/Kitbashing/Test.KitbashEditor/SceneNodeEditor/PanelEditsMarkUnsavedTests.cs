using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Tint;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Shared.Core.Commands;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.SceneNodeEditor
{
    // The mesh and material panels change the model directly, not through commands
    public class PanelEditsMarkUnsavedTests
    {
        AssetEditorTestRunner _runner = null!;
        KitbasherViewModel _editor = null!;
        MeshEditorViewModel _panels = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            _runner.CreateCaContainer();
            _runner.LoadPackFile(TestFiles.KarlPackFile, true);
            _editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(TestFiles.RmvFilePathKarl)!;

            var sceneManager = _runner.GetRequiredServiceInCurrentEditorScope<SceneManager>();
            var mesh = sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!.GetMeshesInLod(0, false)[0];
            _panels = _runner.GetRequiredServiceInCurrentEditorScope<MeshEditorViewModel>();
            _panels.Initialize(mesh);
        }

        [TearDown]
        public void TearDown()
        {
            _panels.Dispose();
            _runner.Dispose();
        }

        [Test]
        public void Showing_a_meshs_panels_or_toggling_what_is_drawn_isnt_a_change()
        {
            _panels.Mesh!.DrawBoundingBox = !_panels.Mesh.DrawBoundingBox;
            Assert.That(_editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Changing_a_texture_path_is_a_change()
        {
            var material = _panels.WsMaterial!;
            var texture = material.MetalRough?.BaseColour ?? material.SpecGloss!.DiffuseMap;
            texture.Path = "test_mask.dds";
            Assert.That(_editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Turning_off_a_texture_is_a_change()
        {
            var material = _panels.WsMaterial!;
            var texture = material.MetalRough?.NormalMap ?? material.SpecGloss!.NormalMap;
            texture.ShouldRenderTexture = !texture.ShouldRenderTexture;
            Assert.That(_editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Changing_one_axis_of_a_material_vector_is_a_change()
        {
            // Karl's material has no tint
            var tint = new TintViewModel(new TintCapability());
            var edits = 0;
            KitbashPanelEditWatcher.Watch(tint, () => edits++);

            tint.TintMask.X.Value += 0.5;

            Assert.That(edits, Is.GreaterThan(0));
        }

        [Test]
        public void Renaming_the_mesh_is_a_change()
        {
            _panels.Mesh!.ModelName += "_renamed";
            Assert.That(_editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Moving_the_pivot_is_a_change()
        {
            _panels.Mesh!.Pivot.X.Value += 1;
            Assert.That(_editor.HasUnsavedChanges, Is.True);
        }
    }
}
