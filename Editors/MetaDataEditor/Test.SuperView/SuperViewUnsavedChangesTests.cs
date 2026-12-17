using Editors.AnimationMeta.Presentation;
using Editors.Shared.Core.Common;
using Editors.Shared.Core.Common.ReferenceModel;
using Editors.SuperView;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.GameFormats.AnimationPack;
using Test.TestingUtility.Shared;

namespace Test.SuperView
{
    public class SuperViewUnsavedChangesTests
    {
        AssetEditorTestRunner _runner = null!;
        IPackFileContainer _output = null!;
        SuperViewViewModel _superView = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [SetUp]
        public void Setup()
        {
            (_runner, _output, _superView) = ThrotSuperView.Open();
        }

        const string PersistentPath = @"animations\battle\persistent\hu17_dlc16_throt_persistent_metadata_alive_0.anm.meta";
        const string AnimationPath = @"animations\battle\humanoid17\throt_whip_catcher\attacks\hu17_whip_catcher_attack_05.anm.meta";

        bool InOutput(string path) => _runner.PackFileService.FindFile(path, _output) != null;

        [Test]
        public void DeletingATag_IsAnUnsavedChange()
        {
            _superView.MetaEditor.Tags.Last().IsSelected = true;
            _superView.MetaEditor.Delete();

            Assert.That(_superView.MetaEditor.HasUnsavedChanges, Is.True);
            Assert.That(_superView.PersistentMetaEditor.HasUnsavedChanges, Is.False);
            Assert.That(_superView.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void AddingAndMovingTags_AreUnsavedChanges()
        {
            var editor = _superView.PersistentMetaEditor;
            editor.Tags[0].IsSelected = true;
            editor.Copy();
            editor.Paste();
            Assert.That(editor.HasUnsavedChanges, Is.True, "paste");

            editor.HasUnsavedChanges = false;
            Assert.That(editor.HasUnsavedChanges, Is.False, "after saving");
            editor.Tags.Last().IsSelected = true;
            editor.MoveUpActionCommand.Execute(null);
            Assert.That(editor.HasUnsavedChanges, Is.True, "move");
        }

        // The tab's name turns red through this
        [Test]
        public void TheTabHearsAboutUnsavedChanges_InEitherFile()
        {
            var heard = new List<bool>();
            _superView.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(_superView.HasUnsavedChanges))
                    heard.Add(_superView.HasUnsavedChanges);
            };

            foreach (var editor in new[] { _superView.MetaEditor, _superView.PersistentMetaEditor })
            {
                editor.Tags[0].Variables.Single(x => x.FieldName == "Start Time").ValueAsString = "0.5";
                Assert.That(heard.LastOrDefault(), Is.True, "edit");

                Assert.That(_superView.Save(), Is.True);
                Assert.That(heard.Last(), Is.False, "save");
            }
        }

        [Test]
        public void Save_WritesOnlyTheFileThatChanged()
        {
            _superView.MetaEditor.Tags[0].Variables.Single(x => x.FieldName == "Start Time").ValueAsString = "0.5";

            Assert.That(_superView.Save(), Is.True);

            Assert.That(InOutput(AnimationPath), Is.True);
            Assert.That(InOutput(PersistentPath), Is.False);
            Assert.That(_superView.HasUnsavedChanges, Is.False);
        }

        // Both META files come from the game, and the project has its own copy of each
        [TestCase(true)]
        [TestCase(false)]
        public void Save_AsksBeforeOverwritingTheProjects_OnlyForTheFileThatChanged(bool overwrite)
        {
            foreach (var path in new[] { AnimationPath, PersistentPath })
            {
                var game = _runner.PackFileService.FindFile(path)!;
                _runner.PackFileService.AddFilesToPack(_output, [new NewPackFileEntry(System.IO.Path.GetDirectoryName(path)!, new PackFile(game.Name, new MemorySource(game.DataSource.ReadData())))]);
            }
            var projects = _runner.PackFileService.FindFile(AnimationPath, _output)!;
            var bytes = projects.DataSource.ReadData();
            _superView.MetaEditor.Tags[0].Variables.Single(x => x.FieldName == "Start Time").ValueAsString = "0.5";
            Answer(overwrite ? ShowMessageBoxResult.OK : ShowMessageBoxResult.Cancel);
            _runner.Dialogs.Invocations.Clear();

            using var scope = _runner.ServiceProvider.CreateScope();
            Assert.That(scope.ServiceProvider.GetRequiredService<EditorSaveService>().Save(_superView), Is.EqualTo(overwrite));

            ExpectQuestions(1);
            Assert.That(_runner.PackFileService.FindFile(AnimationPath, _output)!.DataSource.ReadData().SequenceEqual(bytes), Is.EqualTo(!overwrite));
            Assert.That(_superView.HasUnsavedChanges, Is.EqualTo(!overwrite));
        }

        [Test]
        public void Save_WithNothingChanged_WritesNothing()
        {
            Assert.That(_superView.Save(), Is.True);
            Assert.That(InOutput(AnimationPath), Is.False);
            Assert.That(InOutput(PersistentPath), Is.False);
        }

        [Test]
        public void Save_KeepsTheSavedFileOpen_WhenAnotherPackOverridesIt()
        {
            var other = _runner.PackFileService.CreateNewPackFileContainer("other", PackFileCAType.MOD);
            var othersVersion = new PackFile(_superView.MetaEditor.CurrentFile.Name, _superView.MetaEditor.CurrentFile.DataSource);
            _runner.PackFileService.AddFilesToPack(other, [new NewPackFileEntry(System.IO.Path.GetDirectoryName(AnimationPath)!, othersVersion)]);
            Assume.That(_runner.PackFileService.FindFile(AnimationPath), Is.SameAs(othersVersion));
            DeleteLastTag(_superView.MetaEditor);
            var tags = _superView.MetaEditor.Tags.Count;

            Assert.That(_superView.Save(), Is.True);

            Assert.That(_superView.MetaEditor.CurrentFile, Is.SameAs(_runner.PackFileService.FindFile(AnimationPath, _output)));
            Assert.That(_superView.MetaEditor.Tags, Has.Count.EqualTo(tags));
        }

        BinAnimationViewModel Slots => _superView.SceneObjects[0].FragAndSlotSelection;
        AnimationBinEntryGenericFormat Slot(string name) => Slots.FragmentSlotList.PossibleValues.First(x => x.SlotName == name);

        void Answer(ShowMessageBoxResult answer) => _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(answer);
        void ExpectQuestions(int count) => _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(count));

        static void DeleteLastTag(MetaDataEditorViewModel editor)
        {
            editor.Tags.Last().IsSelected = true;
            editor.Delete();
        }

        [Test]
        public void AnotherSlot_AsksBeforeDroppingTheAnimationsMetaEdits()
        {
            DeleteLastTag(_superView.MetaEditor);
            var tags = _superView.MetaEditor.Tags.Count;
            var slot = Slots.FragmentSlotList.SelectedItem;

            Answer(ShowMessageBoxResult.Cancel);
            Slots.FragmentSlotList.SelectedItem = Slot("ATTACK_3");
            ExpectQuestions(1);
            Assert.That(Slots.FragmentSlotList.SelectedItem, Is.SameAs(slot));
            Assert.That(_superView.MetaEditor.HasUnsavedChanges, Is.True);
            Assert.That(_superView.MetaEditor.Tags, Has.Count.EqualTo(tags));

            Answer(ShowMessageBoxResult.OK);
            var other = Slots.FragmentSlotList.PossibleValues.First(x => x != slot && x.SlotName != "ATTACK_3" && x.MetaFile != slot!.MetaFile);
            Slots.FragmentSlotList.SelectedItem = other;
            ExpectQuestions(2);
            Assert.That(_superView.MetaEditor.HasUnsavedChanges, Is.False);
            Assert.That(Slots.FragmentSlotList.SelectedItem, Is.SameAs(other));
        }

        [Test]
        public void AnotherSlot_KeepsEditsToTheBinsPersistentMeta_WithoutAsking()
        {
            DeleteLastTag(_superView.PersistentMetaEditor);
            var tags = _superView.PersistentMetaEditor.Tags.Count;

            Slots.FragmentSlotList.SelectedItem = Slot("ATTACK_3");

            ExpectQuestions(0);
            Assert.That(_superView.PersistentMetaEditor.HasUnsavedChanges, Is.True);
            Assert.That(_superView.PersistentMetaEditor.Tags, Has.Count.EqualTo(tags));
        }

        [Test]
        public void AnotherBin_AsksFirst()
        {
            DeleteLastTag(_superView.MetaEditor);
            var bin = Slots.FragmentList.SelectedItem;

            Answer(ShowMessageBoxResult.Cancel);
            Slots.FragmentList.SelectedItem = Slots.FragmentList.PossibleValues.First(x => x != bin);

            ExpectQuestions(1);
            Assert.That(Slots.FragmentList.SelectedItem, Is.SameAs(bin));
            Assert.That(_superView.MetaEditor.HasUnsavedChanges, Is.True);
        }

        [TestCase(ShowMessageBoxResult.Cancel)]
        [TestCase(ShowMessageBoxResult.OK)]
        public void AMetaFileReplacedInItsPack_IsLoadedAgain_AfterAskingAboutEdits(ShowMessageBoxResult answer)
        {
            _superView.MetaEditor.Save();
            var old = _superView.MetaEditor.CurrentFile;
            var tags = _superView.MetaEditor.Tags.Count;
            var persistent = _superView.PersistentMetaEditor.CurrentFile;
            DeleteLastTag(_superView.MetaEditor);
            Answer(answer);

            var newFile = new PackFile(old.Name, old.DataSource);
            _runner.PackFileService.AddFilesToPack(_output, [new NewPackFileEntry(System.IO.Path.GetDirectoryName(AnimationPath)!, newFile)]);

            ExpectQuestions(1);
            var reloaded = answer == ShowMessageBoxResult.OK;
            Assert.That(_superView.MetaEditor.CurrentFile, Is.SameAs(reloaded ? newFile : old));
            Assert.That(_superView.MetaEditor.Tags, Has.Count.EqualTo(reloaded ? tags : tags - 1));
            Assert.That(_superView.MetaEditor.HasUnsavedChanges, Is.EqualTo(!reloaded));
            Assert.That(_superView.PersistentMetaEditor.CurrentFile, Is.SameAs(persistent));
        }

        [Test]
        public void DeletingAMetaFile_KeepsTheSuperViewOpen_AndClosingItsPackDoesNot()
        {
            _superView.MetaEditor.Save();
            _superView.PersistentMetaEditor.Save();
            var editors = _runner.ServiceProvider.GetRequiredService<IEditorManager>();

            _runner.PackFileService.DeleteFile(_output, _superView.MetaEditor.CurrentFile);
            Assert.That(editors.GetAllEditors(), Does.Contain(_superView));

            Answer(ShowMessageBoxResult.OK);
            _runner.PackFileService.UnloadPackContainer(_output);
            Assert.That(editors.GetAllEditors(), Does.Not.Contain(_superView));
        }

        [Test]
        public void AnotherMesh_OnTheSameSkeleton_KeepsTheMetaFilesAndTheirEdits()
        {
            DeleteLastTag(_superView.MetaEditor);
            var editor = _runner.GetRequiredServiceInCurrentEditorScope<SceneObjectEditor>();
            var mesh = _runner.PackFileService.FindFile(@"variantmeshes\variantmeshdefinitions\skv_throt.variantmeshdefinition")!;

            editor.SetMesh(_superView.SceneObjects[0].Data, mesh, askBeforeDroppingAnimation: true);

            ExpectQuestions(0);
            Assert.That(_superView.MetaEditor.HasUnsavedChanges, Is.True);
            Assert.That(_superView.PersistentMetaEditor.CurrentFile, Is.Not.Null);
            Assert.That(_superView.SceneObjects[0].Data.MetaDataItems, Is.Not.Empty);
        }
    }
}
