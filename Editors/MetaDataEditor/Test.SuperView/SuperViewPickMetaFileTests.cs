using Editors.AnimationMeta.Presentation;
using Editors.Shared.Core.Common.ReferenceModel;
using Editors.SuperView;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.SuperView
{
    // Any META in the packs can be used with the loaded animation, in place of the one its slot names (#263)
    public class SuperViewPickMetaFileTests
    {
        AssetEditorTestRunner _runner = null!;
        SuperViewViewModel _superView = null!;
        IPackFileContainer _output = null!;

        const string AnimationPath = @"animations\battle\humanoid17\throt_whip_catcher\attacks\hu17_whip_catcher_attack_05.anm.meta";
        const string Attack5Animation = @"animations\battle\humanoid17\throt_whip_catcher\attacks\hu17_whip_catcher_attack_05.anim";

        [SetUp]
        public void Setup() => (_runner, _output, _superView) = ThrotSuperView.Open();

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        SceneObjectViewModel Root => _superView.SceneObjects[0];

        // A META SuperView has not loaded: a copy of ATTACK_5's, as Throt.pack has no other, in the editable pack
        PackFile OtherMeta()
        {
            const string folder = @"animations\battle\humanoid17\mine";
            var path = folder + @"\picked.anm.meta";
            if (_runner.PackFileService.FindFile(path, _output) is { } existing)
                return existing;
            var bytes = _runner.PackFileService.FindFile(AnimationPath)!.DataSource.ReadData();
            _runner.PackFileService.AddFilesToPack(_output, [new NewPackFileEntry(folder, PackFile.CreateFromBytes("picked.anm.meta", bytes))]);
            return _runner.PackFileService.FindFile(path, _output)!;
        }

        void Pick(PackFile? file) => _runner.PackFileDialogs
            .Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>()))
            .Returns(new BrowseDialogResultFile(file != null, file!));

        void Answer(ShowMessageBoxResult answer) => _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(answer);
        void ExpectQuestions(int count) => _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(count));

        static void DeleteLastTag(MetaDataEditorViewModel editor)
        {
            editor.Tags.Last().IsSelected = true;
            editor.DeleteActionCommand.Execute(null);
        }

        [Test]
        public void SuperView_OffersPickingMetaFiles() => Assert.That(Root.CanPickMetaFiles, Is.True);

        [Test]
        public void BrowseMetaFile_LoadsThePickedFile_AndKeepsTheAnimationAndPersistentMeta()
        {
            var other = OtherMeta();
            var persistent = Root.Data.PersistMetaData;
            List<string>? offered = null;
            _runner.PackFileDialogs
                .Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>()))
                .Callback<List<string>>(x => offered = x)
                .Returns(new BrowseDialogResultFile(true, other));

            Root.BrowseMetaFile();

            Assert.That(offered, Is.EqualTo(new[] { ".anm.meta" }));
            Assert.That(Root.Data.MetaData, Is.SameAs(other));
            Assert.That(_superView.MetaEditor.CurrentFile, Is.SameAs(other));
            Assert.That(Root.Data.PersistMetaData, Is.SameAs(persistent));
            Assert.That(_superView.PersistentMetaEditor.CurrentFile, Is.SameAs(persistent));
            Assert.That(Root.Data.AnimationName.Value, Is.EqualTo(Attack5Animation).IgnoreCase);
            Assert.That(_superView.AnimationMetaFilePath, Is.EqualTo(_runner.PackFileService.GetFullPath(other)));
            Assert.That(_superView.CanCreateAnimationMetaFile, Is.False);
        }

        [Test]
        public void BrowsePersistMetaFile_LoadsThePickedFile_AndKeepsTheAnimationMeta()
        {
            var other = OtherMeta();
            var meta = Root.Data.MetaData;
            Pick(other);

            Root.BrowsePersistMetaFile();

            Assert.That(Root.Data.PersistMetaData, Is.SameAs(other));
            Assert.That(_superView.PersistentMetaEditor.CurrentFile, Is.SameAs(other));
            Assert.That(Root.Data.MetaData, Is.SameAs(meta));
            Assert.That(_superView.MetaEditor.CurrentFile, Is.SameAs(meta));
            Assert.That(_superView.PersistentMetaFilePath, Is.EqualTo(_runner.PackFileService.GetFullPath(other)));
        }

        // The case of #263: an animation browsed for, outside any slot, gets a META of the user's choosing
        [Test]
        public void ABrowsedAnimation_CanBeGivenAMeta()
        {
            Root.FragAndSlotSelection.SetAnimationFile(_runner.PackFileService.FindFile(Attack5Animation)!);
            Assert.That(Root.Data.MetaData, Is.Null);

            var meta = _runner.PackFileService.FindFile(AnimationPath)!;
            Pick(meta);
            Root.BrowseMetaFile();

            Assert.That(Root.Data.MetaData, Is.SameAs(meta));
            Assert.That(_superView.MetaEditor.CurrentFile, Is.SameAs(meta));
            Assert.That(_superView.MetaEditor.Tags, Is.Not.Empty);
            Assert.That(Root.Data.AnimationClip, Is.Not.Null);
            Assert.That(_superView.IsAnimationMetaFileNotNamed, Is.False);
        }

        [Test]
        public void CancellingTheBrowser_ChangesNothing()
        {
            var meta = Root.Data.MetaData;
            Pick(null);
            Root.BrowseMetaFile();
            Root.BrowsePersistMetaFile();
            Assert.That(Root.Data.MetaData, Is.SameAs(meta));
            Assert.That(Root.Data.PersistMetaData, Is.Not.Null);
        }

        [Test]
        public void Clearing_UnloadsEachMeta()
        {
            Root.ClearMetaFile();
            Assert.That(Root.Data.MetaData, Is.Null);
            Assert.That(_superView.MetaEditor.CurrentFile, Is.Null);
            Assert.That(_superView.IsAnimationMetaFileNotNamed, Is.True);
            Assert.That(_superView.PersistentMetaEditor.CurrentFile, Is.Not.Null);

            Root.ClearPersistMetaFile();
            Assert.That(Root.Data.PersistMetaData, Is.Null);
            Assert.That(_superView.PersistentMetaEditor.CurrentFile, Is.Null);
            Assert.That(_superView.IsPersistentMetaFileNotNamed, Is.True);
        }

        [Test]
        public void PickingAnotherMeta_AsksBeforeDroppingItsEdits()
        {
            var meta = Root.Data.MetaData;
            DeleteLastTag(_superView.MetaEditor);
            var tags = _superView.MetaEditor.Tags.Count;
            var other = OtherMeta();
            Pick(other);

            Answer(ShowMessageBoxResult.Cancel);
            Root.BrowseMetaFile();
            ExpectQuestions(1);
            Assert.That(Root.Data.MetaData, Is.SameAs(meta));
            Assert.That(_superView.MetaEditor.HasUnsavedChanges, Is.True);
            Assert.That(_superView.MetaEditor.Tags, Has.Count.EqualTo(tags));

            Answer(ShowMessageBoxResult.OK);
            Root.BrowseMetaFile();
            ExpectQuestions(2);
            Assert.That(_superView.MetaEditor.CurrentFile, Is.SameAs(other));
            Assert.That(_superView.MetaEditor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void ClearingAMetaWithEdits_Asks()
        {
            DeleteLastTag(_superView.PersistentMetaEditor);

            Answer(ShowMessageBoxResult.Cancel);
            Root.ClearPersistMetaFile();
            ExpectQuestions(1);
            Assert.That(_superView.PersistentMetaEditor.CurrentFile, Is.Not.Null);
            Assert.That(_superView.PersistentMetaEditor.HasUnsavedChanges, Is.True);
        }

        // Edits to the other file are kept, so picking this one doesn't ask
        [Test]
        public void PickingTheAnimationMeta_KeepsPersistentEdits_WithoutAsking()
        {
            DeleteLastTag(_superView.PersistentMetaEditor);
            var persistentTags = _superView.PersistentMetaEditor.Tags.Count;
            Pick(OtherMeta());

            Root.BrowseMetaFile();

            ExpectQuestions(0);
            Assert.That(_superView.PersistentMetaEditor.HasUnsavedChanges, Is.True);
            Assert.That(_superView.PersistentMetaEditor.Tags, Has.Count.EqualTo(persistentTags));
        }
    }
}
