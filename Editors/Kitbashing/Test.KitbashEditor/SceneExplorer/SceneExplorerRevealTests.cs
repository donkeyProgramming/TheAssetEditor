using System.Collections.ObjectModel;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core.SceneExplorer;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Shared.Core.Commands;
using Shared.Core.Events;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.SceneExplorer
{
    public class SceneExplorerRevealTests
    {
        static (ObservableCollection<SceneExplorerNode> Rows, MainEditableNode Model) LoadKarlTree(AssetEditorTestRunner runner)
        {
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true);
            runner.CommandFactory.Create<OpenEditorCommand>().Execute(TestFiles.RmvFilePathKarl);

            var sceneManager = runner.GetRequiredServiceInCurrentEditorScope<SceneManager>();
            var rows = new ObservableCollection<SceneExplorerNode>();
            SceneExplorerNodeBuilder.Update(rows, sceneManager.RootNode, true);
            return (rows, sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!);
        }

        [Test]
        public void A_mesh_in_a_collapsed_lod_gets_every_row_above_it_expanded()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            var (rows, model) = LoadKarlTree(runner);
            var mesh = model.GetMeshesInLod(1, false).First();

            var path = SceneExplorerReveal.FindPath(rows, mesh);

            Assert.That(path, Is.Not.Null);
            Assert.That(path![^1].Content, Is.SameAs(mesh));
            Assert.That(path.SkipLast(1).Any(x => x.Content.IsExpanded == false), Is.True, "LOD1 starts collapsed");
            for (var i = 1; i < path.Count; i++)
                Assert.That(path[i - 1].Children, Does.Contain(path[i]));

            SceneExplorerReveal.ExpandAncestors(path);

            Assert.That(path.SkipLast(1).Select(x => x.Content.IsExpanded), Is.All.True);
        }

        [Test]
        public void The_target_row_itself_is_not_expanded()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            var (rows, model) = LoadKarlTree(runner);
            var lodGroup = model.Children.OfType<ISceneNode>().First();
            lodGroup.IsExpanded = false;

            var path = SceneExplorerReveal.FindPath(rows, lodGroup)!;
            SceneExplorerReveal.ExpandAncestors(path);

            Assert.That(lodGroup.IsExpanded, Is.False);
        }

        [Test]
        public void A_node_without_a_row_has_no_path()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            var (rows, _) = LoadKarlTree(runner);

            Assert.That(SceneExplorerReveal.FindPath(rows, new GroupNode("not in the scene")), Is.Null);
        }

        [Test]
        public void The_newest_pick_is_revealed_and_a_shrunk_selection_falls_back_to_its_first_object()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            var (_, model) = LoadKarlTree(runner);
            var meshes = model.GetMeshesInLod(0, false);
            Assert.That(meshes, Has.Count.GreaterThan(2));

            // Ctrl-click adds meshes[2] to a selection holding 0 and 1
            Assert.That(SceneExplorerReveal.PickNodeToReveal([meshes[0], meshes[2], meshes[1]], [meshes[0], meshes[1]]), Is.SameAs(meshes[2]));
            // Several new ones: the last one picked
            Assert.That(SceneExplorerReveal.PickNodeToReveal([meshes[0], meshes[1]], []), Is.SameAs(meshes[1]));
            // Nothing new (a mesh was deselected): the first one still selected
            Assert.That(SceneExplorerReveal.PickNodeToReveal([meshes[1]], [meshes[0], meshes[1]]), Is.SameAs(meshes[1]));
            Assert.That(SceneExplorerReveal.PickNodeToReveal(new List<ISelectable>(), [meshes[0]]), Is.Null);
        }
    }
}
