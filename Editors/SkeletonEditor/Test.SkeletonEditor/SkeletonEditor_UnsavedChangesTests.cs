using AssetEditor.Hosting;
using Editor.VisualSkeletonEditor;
using Editor.VisualSkeletonEditor.SkeletonEditor;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.ByteParsing;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.GameFormats.Animation;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.SkeletonEditor
{
    // The skeleton editor tracks unsaved changes, so closing it warns and a reload after another program changed
    // its file asks first instead of throwing the edits away.
    // Everything stays in memory: noticing a change on disk is the folder project's job (tested in Shared.CoreTest),
    // the editor only reacts to the event it raises, so the tests raise that event themselves
    internal class SkeletonEditor_UnsavedChangesTests
    {
        const string SkeletonPath = @"animations\skeletons\humanoid01.anim";

        AssetEditorTestRunner _runner = null!;
        EditorManager _editors = null!;
        IPackFileContainer _project = null!;
        byte[] _skeletonBytes = null!;
        int _asked;
        bool _answer;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new SkeletonEditorPlugin()]);
            _runner.CreateCaContainer();
            _editors = (EditorManager)_runner.ServiceProvider.GetRequiredService<IEditorManager>();
            _asked = 0;
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(() => { _asked++; return _answer ? ShowMessageBoxResult.OK : ShowMessageBoxResult.Cancel; });

            var karlPack = _runner.LoadPackFile(PathHelper.GetDataFile("Karl_and_celestialgeneral.pack"), false)!;
            _skeletonBytes = _runner.PackFileService.FindFile(SkeletonPath, karlPack)!.DataSource.ReadData();
            _runner.PackFileService.UnloadPackContainer(karlPack);

            _project = _runner.CreateEmptyPackFile("Project", true);
            var skeleton = new PackFile(Path.GetFileName(SkeletonPath), new MemorySource(_skeletonBytes));
            _runner.PackFileService.AddFilesToPack(_project, [new NewPackFileEntry(Path.GetDirectoryName(SkeletonPath)!, skeleton)]);
        }

        PackFile ProjectSkeleton => _runner.PackFileService.FindFile(SkeletonPath, _project)!;

        SkeletonEditorViewModel Open() =>
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute<SkeletonEditorViewModel>(ProjectSkeleton, SkeletonEditorPlugin.SkeletonEditor);

        // What a folder project does when another program writes the file: new contents, then the event
        void ChangeOnDisk()
        {
            var file = ProjectSkeleton;
            file.DataSource = new MemorySource(_skeletonBytes);
            _runner.ServiceProvider.GetRequiredService<IGlobalEventHub>().PublishGlobalEvent(new PackFileContainerFilesChangedOnDiskEvent(_project, [file]));
        }

        [Test]
        public void Edits_AreUnsavedUntilSaved()
        {
            var editor = Open();
            Assert.That(editor.HasUnsavedChanges, Is.False, "after loading");

            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            Assert.That(editor.HasUnsavedChanges, Is.False, "selecting a bone");

            editor.SelectedBoneName = "renamed";
            Assert.That(editor.HasUnsavedChanges, Is.True, "rename");
            Assert.That(editor.Save(), Is.True);
            Assert.That(editor.HasUnsavedChanges, Is.False, "after saving");

            editor.SelectedBoneTranslationOffset.Z.Value = 10;
            Assert.That(editor.HasUnsavedChanges, Is.True, "move");
            Assert.That(editor.Save(), Is.True);

            editor.Delete();
            Assert.That(editor.HasUnsavedChanges, Is.True, "delete");
            Assert.That(editor.Save(), Is.True);

            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_right", editor.Bones);
            Assert.That(editor.HasUnsavedChanges, Is.False, "selecting another bone");
            editor.DuplicateBoneAction();
            Assert.That(editor.HasUnsavedChanges, Is.True, "duplicate");
            Assert.That(editor.Save(), Is.True);

            editor.SourceSkeletonName = "other";
            Assert.That(editor.HasUnsavedChanges, Is.True, "source skeleton name");
        }

        [Test]
        public void ChangedOnDisk_WithoutEdits_ReloadsWithoutAsking()
        {
            var editor = Open();
            var index = _editors.CurrentEditorsList.IndexOf(editor);

            ChangeOnDisk();

            Assert.That(_asked, Is.EqualTo(0));
            var reloaded = _editors.CurrentEditorsList[index] as SkeletonEditorViewModel;
            Assert.That(reloaded, Is.Not.Null.And.Not.SameAs(editor));
            Assert.That(reloaded!.CurrentFile, Is.SameAs(editor.CurrentFile));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChangedOnDisk_WithEdits_AsksFirst(bool answer)
        {
            var editor = Open();
            var index = _editors.CurrentEditorsList.IndexOf(editor);
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBoneName = "renamed";
            _answer = answer;

            ChangeOnDisk();

            Assert.That(_asked, Is.EqualTo(1));
            var current = (SkeletonEditorViewModel)_editors.CurrentEditorsList[index];
            if (answer)
            {
                Assert.That(current, Is.Not.SameAs(editor));
                Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", current.Bones), Is.Not.Null);
                Assert.That(current.HasUnsavedChanges, Is.False);
            }
            else
            {
                Assert.That(current, Is.SameAs(editor));
                Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("renamed", current.Bones), Is.Not.Null);
            }
        }

        [Test]
        public void A_skeleton_that_cant_be_read_opens_no_tab()
        {
            ProjectSkeleton.DataSource = new UnreadableSource();

            Assert.That(() => Open(), Throws.Exception.With.InnerException.InstanceOf<IOException>());

            Assert.That(_editors.CurrentEditorsList, Is.Empty);
        }

        [Test]
        public void ChangedOnDisk_ToSomethingThatCantBeRead_KeepsTheOpenEditor()
        {
            var editor = Open();
            var file = ProjectSkeleton;
            file.DataSource = new UnreadableSource();

            _runner.ServiceProvider.GetRequiredService<IGlobalEventHub>().PublishGlobalEvent(new PackFileContainerFilesChangedOnDiskEvent(_project, [file]));

            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { editor }));
            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones), Is.Not.Null);
        }

        // Saving after the error would write the open skeleton over the file that couldn't be read
        [Test]
        public void Loading_a_skeleton_that_cant_be_read_leaves_the_open_one_as_it_was()
        {
            var editor = Open();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            var broken = new PackFile("broken.anim", new UnreadableSource());
            _runner.PackFileService.AddFilesToPack(_project, [new NewPackFileEntry("animations", broken)]);

            Assert.That(() => editor.LoadFile(broken), Throws.InstanceOf<IOException>());

            Assert.That(editor.CurrentFile, Is.SameAs(ProjectSkeleton));
            Assert.That(editor.SkeletonName, Is.EqualTo(SkeletonPath));
            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones), Is.Not.Null);
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Loading_the_open_file_again_reads_it_again()
        {
            var editor = Open();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBoneName = "renamed";

            editor.LoadFile(ProjectSkeleton);

            Assert.That(editor.HasUnsavedChanges, Is.False);
            Assert.That(editor.Save(), Is.True);
            Assert.That(SavedBoneNames(ProjectSkeleton), Does.Contain("upperleg_left").And.Not.Contain("renamed"));
        }

        static IEnumerable<string> SavedBoneNames(PackFile file) => AnimationFile.Create(file).Bones.Select(x => x.Name);

        [Test]
        public void Save_as_writes_both_files_under_the_new_name_and_carries_on_with_them()
        {
            var editor = Open();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBoneName = "renamed";
            AnswerSaveDialogWith(@"animations\skeletons\copy.anim");

            Assert.That(editor.CanSaveAs, Is.True);
            Assert.That(editor.SaveAs(), Is.True);

            var copy = _runner.PackFileService.FindFile(@"animations\skeletons\copy.anim", _project)!;
            Assert.That(SavedBoneNames(copy), Does.Contain("renamed"));
            Assert.That(_runner.PackFileService.FindFile(@"animations\skeletons\copy.bone_inv_trans_mats", _project), Is.Not.Null);
            Assert.That(SavedBoneNames(ProjectSkeleton), Does.Contain("upperleg_left"));
            Assert.That(_runner.PackFileService.FindFile(@"animations\skeletons\humanoid01.bone_inv_trans_mats", _project), Is.Null);
            Assert.That(editor.CurrentFile, Is.SameAs(copy));
            Assert.That(editor.DisplayName, Is.EqualTo("copy.anim"));
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Saving_a_deleted_skeleton_asks_where_to_save_it()
        {
            var editor = Open();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBoneName = "renamed";
            _runner.PackFileService.DeleteFile(_project, ProjectSkeleton);
            AnswerSaveDialogWith(@"animations\skeletons\kept.anim");

            Assert.That(editor.Save(), Is.True);

            Assert.That(_runner.PackFileService.FindFile(SkeletonPath, _project), Is.Null);
            Assert.That(_runner.PackFileService.FindFile(@"animations\skeletons\kept.anim", _project), Is.SameAs(editor.CurrentFile));
        }

        void AnswerSaveDialogWith(string path) =>
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, path));

        // A skeleton opened from another pack is saved as a copy in the editable project. The editor follows that copy,
        // so a later change to it on disk is noticed
        [Test]
        public void Save_KeepsWatchingTheSavedFile()
        {
            var source = _runner.CreateEmptyPackFile("Source", false);
            var sourceSkeleton = new PackFile(Path.GetFileName(SkeletonPath), new MemorySource(_skeletonBytes));
            _runner.PackFileService.AddFilesToPack(source, [new NewPackFileEntry(Path.GetDirectoryName(SkeletonPath)!, sourceSkeleton)]);
            _runner.PackFileService.DeleteFile(_project, ProjectSkeleton);

            var editor = _runner.CommandFactory.Create<OpenEditorCommand>().Execute<SkeletonEditorViewModel>(sourceSkeleton, SkeletonEditorPlugin.SkeletonEditor);
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBoneName = "renamed";

            Assert.That(editor.Save(), Is.True);

            Assert.That(editor.CurrentFile, Is.Not.SameAs(sourceSkeleton));
            Assert.That(editor.CurrentFile, Is.SameAs(ProjectSkeleton));
        }

        // Fails every read, as a file another program holds open does
        sealed class UnreadableSource : IDataSource
        {
            public long Size => 0;
            public CompressionFormat CompressionFormat => CompressionFormat.None;
            public byte[] ReadData() => throw new IOException("The file is being used by another process.");
            public byte[] PeekData(int size) => ReadData();
            public ByteChunk ReadDataAsChunk() => new ByteChunk(ReadData());
        }
    }
}
