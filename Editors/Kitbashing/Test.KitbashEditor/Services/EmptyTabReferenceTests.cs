using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Services;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Shared.Core.Commands;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Services
{
    // A Kitbash tab opened from the Editors menu has no model when a reference is imported into it
    public class EmptyTabReferenceTests
    {
        [Test]
        public void Reference_imported_into_an_empty_tab_is_kept_when_a_model_is_opened()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true);
            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor) as KitbasherViewModel;
            Assert.That(editor, Is.Not.Null);

            var sceneManager = runner.GetRequiredServiceInCurrentEditorScope<SceneManager>();
            Assert.That(sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel), Is.Not.Null, "an empty tab still has the editable model node its commands use");

            var karl = runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!;
            runner.GetRequiredServiceInCurrentEditorScope<KitbashSceneCreator>().LoadReference(karl);

            editor!.LoadFile(karl);

            var rootChildren = sceneManager.RootNode.Children;
            Assert.That(rootChildren.Count(x => x.Name == SpecialNodes.EditableModel), Is.EqualTo(1));
            Assert.That(rootChildren.Count(x => x.Name == SpecialNodes.ReferenceMeshs), Is.EqualTo(1));
            Assert.That(rootChildren.OfType<SkeletonNode>().Count(), Is.EqualTo(1));

            var references = sceneManager.GetNodeByName<GroupNode>(SpecialNodes.ReferenceMeshs)!;
            Assert.That(references.Children, Has.Count.EqualTo(1), "the reference imported before the model is still there");

            var model = sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!;
            Assert.That(model.GetMeshesInLod(0, false), Is.Not.Empty);
        }
    }
}
