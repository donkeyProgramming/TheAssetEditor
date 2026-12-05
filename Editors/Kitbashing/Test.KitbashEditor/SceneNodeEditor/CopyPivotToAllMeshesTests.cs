using Editors.KitbasherEditor.ViewModels;
using Editors.KitbasherEditor.ViewModels.SceneExplorer.Nodes.Rmv2;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Commands;
using Shared.Core.Events;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;
using Editors.KitbasherEditor;

namespace Test.KitbashEditor.SceneNodeEditor
{
    public class CopyPivotToAllMeshesTests
    {
        [Test]
        public void Undo_puts_back_each_meshes_own_pivot()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true);
            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute(TestFiles.RmvFilePathKarl) as KitbasherViewModel;
            Assert.That(editor, Is.Not.Null);

            var sceneManager = runner.GetRequiredServiceInCurrentEditorScope<SceneManager>();
            var meshes = sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!.GetMeshesInLod(0, false);
            Assert.That(meshes, Has.Count.GreaterThan(1));
            for (var i = 0; i < meshes.Count; i++)
                meshes[i].PivotPoint = new Vector3(i, 0, 0);
            var pivotsBefore = meshes.Select(x => x.PivotPoint).ToList();

            var meshViewModel = runner.GetRequiredServiceInCurrentEditorScope<MeshViewModel>();
            meshViewModel.Initialize(meshes[0]);
            meshViewModel.Pivot.X.Value = 5;
            meshViewModel.Pivot.Y.Value = 6;
            meshViewModel.Pivot.Z.Value = 7;
            meshViewModel.CopyPivotToAllMeshesCommand.Execute(null);
            Assert.That(meshes.Select(x => x.PivotPoint), Is.All.EqualTo(new Vector3(5, 6, 7)));

            runner.GetRequiredServiceInCurrentEditorScope<CommandManager>().Undo();

            // Mesh 0's own pivot field edit isn't on the undo stack, so it keeps 5,6,7
            Assert.That(meshes.Skip(1).Select(x => x.PivotPoint), Is.EqualTo(pivotsBefore.Skip(1)));
            Assert.That(meshes[0].PivotPoint, Is.EqualTo(new Vector3(5, 6, 7)));
        }
    }
}
