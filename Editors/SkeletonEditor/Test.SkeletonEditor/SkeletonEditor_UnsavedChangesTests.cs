using Moq;
using System.IO;
using Editor.VisualSkeletonEditor;
using AssetEditor.Services;
using Editor.VisualSkeletonEditor.SkeletonEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.SkeletonEditor
{
    // The skeleton editor tracks unsaved changes, so closing it warns and a reload after another program changed
    // its file in a folder project asks first instead of throwing the edits away
    internal class SkeletonEditor_UnsavedChangesTests
    {
        const string SkeletonPath = @"animations\skeletons\humanoid01.anim";

        string _dir = null!;
        AssetEditorTestRunner _runner = null!;
        EditorManager _editors = null!;
        SystemFolderContainer _project = null!;
        byte[] _skeletonBytes = null!;
        int _asked;
        bool _answer;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new SkeletonEditorPlugin()]);
            _runner.CreateCaContainer();
            _editors = (EditorManager)_runner.ServiceProvider.GetRequiredService<IEditorManager>();
            _asked = 0;
            _editors.AskToReloadChangedFile = (_, _) => { _asked++; return _answer; };

            var karlPack = _runner.LoadPackFile(PathHelper.GetDataFile("Karl_and_celestialgeneral.pack"), false)!;
            _skeletonBytes = _runner.PackFileService.FindFile(SkeletonPath, karlPack)!.DataSource.ReadData();
            _runner.PackFileService.UnloadPackContainer(karlPack);

            _dir = Path.Combine(Path.GetTempPath(), "SkeletonUnsaved_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_dir, "animations", "skeletons"));
            File.WriteAllBytes(Path.Combine(_dir, SkeletonPath), _skeletonBytes);
            WaitUntilReadable(Path.Combine(_dir, SkeletonPath));

            // No watcher: the tests raise the change themselves, so they don't depend on its timing
            _project = new SystemFolderContainer(_dir, new FileSystemAccess());
            _runner.PackFileService.AddContainer(_project, true);
        }

        // A virus scanner can hold a file it just saw written for a moment; reading it then fails with "being used by
        // another process", which the editor reports as a failed load
        static void WaitUntilReadable(string path)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    using var _ = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    return;
                }
                catch (IOException) when (clock.ElapsedMilliseconds < 5000)
                {
                    Thread.Sleep(20);
                }
            }
        }

        [TearDown]
        public void TearDown()
        {
            _project.Dispose();
            Directory.Delete(_dir, true);
        }

        SkeletonEditorViewModel Open() =>
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute<SkeletonEditorViewModel>(_runner.PackFileService.FindFile(SkeletonPath, _project)!, SkeletonEditorPlugin.SkeletonEditor);

        void ChangeOnDisk()
        {
            var file = _runner.PackFileService.FindFile(SkeletonPath, _project)!;
            var absolutePath = Path.Combine(_dir, SkeletonPath);
            File.WriteAllBytes(absolutePath, _skeletonBytes);
            WaitUntilReadable(absolutePath);
            file.DataSource = new FileSystemSource(absolutePath);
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

            // Cleared by hand from here on: saving again within milliseconds can find the file still locked by a
            // virus scanner looking at the previous write
            editor.SelectedBoneTranslationOffset.Z.Value = 10;
            Assert.That(editor.HasUnsavedChanges, Is.True, "move");
            editor.HasUnsavedChanges = false;

            editor.DeleteBoneAction();
            Assert.That(editor.HasUnsavedChanges, Is.True, "delete");
            editor.HasUnsavedChanges = false;

            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_right", editor.Bones);
            Assert.That(editor.HasUnsavedChanges, Is.False, "selecting another bone");
            editor.DuplicateBoneAction();
            Assert.That(editor.HasUnsavedChanges, Is.True, "duplicate");
            editor.HasUnsavedChanges = false;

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

        // A skeleton that can't be read is reported through IStandardDialogs, so a test gets the mock, not a window
        [Test]
        public void A_skeleton_that_cant_be_read_is_reported_through_the_dialogs_service()
        {
            using (File.Open(Path.Combine(_dir, SkeletonPath), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Open();

            _runner.Dialogs.Verify(x => x.ShowDialogBox(It.Is<string>(m => m.StartsWith("Unable to load skeleton")), It.IsAny<string>()), Times.Once);
        }

        // After saving, the editor's file is the one in the folder project, so a later change to it on disk is noticed
        [Test]
        public void Save_KeepsWatchingTheSavedFile()
        {
            var editor = Open();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBoneName = "renamed";

            Assert.That(editor.Save(), Is.True);

            Assert.That(editor.CurrentFile, Is.SameAs(_runner.PackFileService.FindFile(SkeletonPath, _project)));
        }
    }
}
