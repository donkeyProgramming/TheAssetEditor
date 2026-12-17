using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Core;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Shared.Core.Commands;
using Shared.Core.Events;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Commands
{
    internal class UndoOrderTests
    {
        private AssetEditorTestRunner _runner;
        private KitbasherViewModel _editor;
        private Rmv2LodNode _lod;

        [SetUp]
        public void SetUp()
        {
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            _runner.CreateCaContainer();
            _runner.LoadPackFile(TestFiles.KarlPackFile, false, loadAsGamePack: true);
            _runner.CreateOutputPack();

            var karl = _runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!;
            _editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(karl, KitbasherPlugin.KitbashEditor)!;
            var model = _runner.GetRequiredServiceInCurrentEditorScope<SceneManager>().GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!;
            _lod = model.Children.OfType<Rmv2LodNode>().First();
        }

        [TearDown]
        public void TearDown() => _runner.Dispose();

        [Test]
        public void Undoing_a_deletion_puts_the_meshes_back_where_they_were()
        {
            var original = _lod.Children.ToList();
            Assert.That(original, Has.Count.GreaterThan(3));
            var commandFactory = _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>();
            void Delete(params ISceneNode[] nodes) => commandFactory.CreateWithBuilder<DeleteObjectsCommand>()
                .Configure(x => x.Configure(nodes.Cast<ISelectable>().ToList())).BuildAndExecute();

            Delete(original[0]);
            _editor.Undo();
            Assert.That(_lod.Children, Is.EqualTo(original), "the first");

            Delete(original[2], original[0], original[1]);
            _editor.Undo();
            Assert.That(_lod.Children, Is.EqualTo(original), "several, selected in another order");

            Delete(original[1]);
            Delete(original[0]);
            _editor.Undo();
            _editor.Undo();
            Assert.That(_lod.Children, Is.EqualTo(original), "one after another");
            Assert.That(_editor.HasUnsavedChanges, Is.False);

            Delete(original[^1]);
            _lod.RemoveObject(original[0]);
            _editor.Undo();
            Assert.That(_lod.Children, Is.EqualTo(original.Skip(1)), "with fewer meshes than there were");
        }

        [Test]
        public void Undoing_a_command_that_moves_or_replaces_meshes_puts_them_back_where_they_were()
        {
            // Two meshes that can be combined
            _lod.InsertObject(0, SceneNodeHelper.CloneNode((Rmv2MeshNode)_lod.Children[1]));
            var group = new GroupNode("group") { IsUngroupable = true, IsSelectable = true };
            _lod.InsertObject(1, group);
            foreach (var mesh in _lod.Children.OfType<Rmv2MeshNode>().TakeLast(2).ToList())
            {
                _lod.RemoveObject(mesh);
                group.AddObject(mesh);
            }

            var children = _lod.Children.ToList();
            var groupChildren = group.Children.ToList();
            var meshes = children.OfType<Rmv2MeshNode>().ToList();
            Assert.That(meshes, Has.Count.GreaterThanOrEqualTo(3));
            var commandFactory = _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>();

            void Check<T>(string name, Action<T> configure) where T : class, IAeUndoCommandCommand
            {
                _runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>().SetState(new ObjectSelectionState());
                commandFactory.CreateWithBuilder<T>().Configure(configure).BuildAndExecute();
                Assert.That(_lod.Children.SequenceEqual(children) && group.Children.SequenceEqual(groupChildren), Is.False, name + " did nothing");
                Assert.That(_editor.HasUnsavedChanges, Is.True, name);

                _editor.Undo();
                Assert.That(_lod.Children, Is.EqualTo(children), name);
                Assert.That(group.Children, Is.EqualTo(groupChildren), name);
                Assert.That(children.Select(x => x.Parent), Is.All.SameAs(_lod), name);
                Assert.That(groupChildren.Select(x => x.Parent), Is.All.SameAs(group), name);
                Assert.That(_editor.HasUnsavedChanges, Is.False, name);
            }

            Check<GroupObjectsCommand>("group", x => x.Configure(_lod, [meshes[1], meshes[0]]));
            Check<GroupObjectsCommand>("group with one from another group", x => x.Configure(_lod, [meshes[0], (ISelectable)groupChildren[0]]));
            Check<AddObjectsToGroupCommand>("add to group", x => x.Configure(group, [meshes[0], meshes[1]]));
            Check<UnGroupObjectsCommand>("ungroup one", x => x.Configure(_lod, [(ISelectable)groupChildren[0]], group));
            Check<UnGroupObjectsCommand>("ungroup all", x => x.Configure(_lod, groupChildren.Cast<ISelectable>().ToList(), group));
            Check<CombineMeshCommand>("combine", x => x.Configure([meshes[0], meshes[1], meshes[2]]));
            Check<DivideObjectIntoSubmeshesCommand>("divide", x => x.Configure(meshes[0], true));
            Check<DivideObjectIntoSubmeshesCommand>("divide in a group", x => x.Configure((IEditableGeometry)groupChildren[0], true));
            Check<DuplicateFacesCommand>("split faces off", x => x.Configure(meshes[0], [0], true));
        }
    }
}
