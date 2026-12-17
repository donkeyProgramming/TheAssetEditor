using Editors.AnimationFragmentEditor;
using Editors.AnimationFragmentEditor.AnimationPack;
using Editors.Shared.Core.Editors.TextEditor;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.AnimationPack;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes.Wh3;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    public class AnimPackEditorUndoTests
    {
        static AnimationBinWh3 Set(string name) => new($@"animations/database/battle/bin/{name}.bin")
        {
            TableVersion = 4,
            TableSubVersion = 3,
            Name = name,
            Unknown = "",
            MountBin = "",
            SkeletonName = "humanoid01",
            LocomotionGraph = "animations/locomotion_graphs/entity_locomotion_graph.xml",
        };

        AssetEditorTestRunner _runner = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        AnimPackViewModel Open()
        {
            var pack = new AnimationPackFileDatabase("animations/database/battle/bin/undo_test.animpack");
            pack.AddFile(Set("first_set"));
            pack.AddFile(Set("second_set"));

            var runner = _runner = new AppTestRunner();
            var output = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(output, [new NewPackFileEntry("animations/database/battle/bin", PackFile.CreateFromBytes("undo_test.animpack", AnimationPackSerializer.ConvertToBytes(pack)))]);
            var file = runner.PackFileService.FindFile(@"animations\database\battle\bin\undo_test.animpack")!;
            return runner.CommandFactory.Create<OpenEditorCommand>().Execute<AnimPackViewModel>(file, AnimationFragmentEditorPlugin.AnimationPackEditor);
        }

        // A set made in an empty tab would have no AnimPack to be saved in
        [Test]
        public void New_AnimationSet_is_greyed_out_until_an_AnimPack_is_open()
        {
            var animPack = Open().CurrentFile;
            var editor = (AnimPackViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(AnimationFragmentEditorPlugin.AnimationPackEditor);
            var newAnimationSet = editor.CreateEmptyWarhammer3AnimSetFileActionCommand;
            var heard = new List<bool>();
            newAnimationSet.CanExecuteChanged += (_, _) => heard.Add(newAnimationSet.CanExecute(null));
            Assert.That(newAnimationSet.CanExecute(null), Is.False);

            editor.LoadFile(animPack);

            Assert.That(heard, Is.EqualTo(new[] { true }));
            Assert.That(editor.CanSaveAs, Is.True);
        }

        // Saving after the error would write the open AnimPack over the file that couldn't be read
        [Test]
        public void A_file_that_cant_be_read_leaves_the_open_one_as_it_was()
        {
            var editor = Open();
            var open = editor.CurrentFile;
            var broken = PackFile.CreateFromBytes("broken.animpack", [1, 2, 3]);
            _runner.PackFileService.AddFilesToPack(_runner.PackFileService.GetEditablePack()!, [new NewPackFileEntry("animations", broken)]);

            Assert.That(() => editor.LoadFile(broken), Throws.Exception);

            Assert.That(editor.CurrentFile, Is.SameAs(open));
            Assert.That(editor.AnimationPackItems.PossibleValues, Has.Count.EqualTo(2));
        }

        [Test]
        public void Removing_a_file_is_unsaved_and_undoes_and_redoes()
        {
            var editor = Open();
            Assert.That(editor.AnimationPackItems.PossibleValues, Has.Count.EqualTo(2));
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.AnimationPackItems.SelectedItem = editor.AnimationPackItems.PossibleValues[0];
            editor.RemoveActionCommand.Execute(null);
            Assert.That(editor.AnimationPackItems.PossibleValues.Select(x => x.FileName), Is.EqualTo(new[] { "animations/database/battle/bin/second_set.bin" }));
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.UndoCommand.Execute(null);
            Assert.That(editor.AnimationPackItems.PossibleValues, Has.Count.EqualTo(2));
            Assert.That(editor.AnimationPackItems.SelectedItem?.FileName, Is.EqualTo("animations/database/battle/bin/first_set.bin"));
            Assert.That(editor.HasUnsavedChanges, Is.False);
            Assert.That(editor.AnimationPackItems.PossibleValues.Any(x => x.IsChanged.Value), Is.False, "files undone to their saved state aren't marked changed");

            editor.RedoCommand.Execute(null);
            Assert.That(editor.AnimationPackItems.PossibleValues, Has.Count.EqualTo(1));
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        // The tab's name turns red through this
        [Test]
        public void The_tab_hears_about_typed_text()
        {
            var editor = Open();
            editor.AnimationPackItems.SelectedItem = editor.AnimationPackItems.PossibleValues[0];
            var text = editor.SelectedItemViewModel.Text;
            var heard = new List<bool>();
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ISaveEditor.HasUnsavedChanges))
                    heard.Add(editor.HasUnsavedChanges);
            };

            editor.SelectedItemViewModel.Text = text + " ";
            Assert.That(heard.Last(), Is.True);

            editor.SelectedItemViewModel.Text = text;
            Assert.That(heard.Last(), Is.False, "typing undone");
        }

        [Test]
        public void Copy_and_paste_work_on_the_selected_files_text()
        {
            var editor = Open();
            var textBox = new Mock<ITextEditor>();
            Assert.That((editor.CanCopy, editor.CanPaste), Is.EqualTo((false, false)), "no file selected");

            editor.AnimationPackItems.SelectedItem = editor.AnimationPackItems.PossibleValues[0];
            editor.SelectedItemViewModel.SetEditor(textBox.Object);
            Assert.That((editor.CanCopy, editor.CanPaste), Is.EqualTo((true, true)));

            editor.Copy();
            textBox.Verify(x => x.Copy(), Times.Once);
            editor.Paste();
            textBox.Verify(x => x.Paste(), Times.Once);

            editor.AnimationPackItems.SelectedItem = null;
            editor.SelectedItemViewModel.SetEditor(textBox.Object);
            Assert.That((editor.CanCopy, editor.CanPaste), Is.EqualTo((false, false)), "the empty text box shows no file");
        }

        [Test]
        public void The_tab_follows_save_as_and_a_rename()
        {
            var editor = Open();
            var original = editor.CurrentFile;
            var originalBytes = original.DataSource.ReadData();
            Assert.That(editor.DisplayName, Is.EqualTo("undo_test.animpack"));
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, @"animations\mine.animpack"));

            editor.AnimationPackItems.SelectedItem = editor.AnimationPackItems.PossibleValues[0];
            editor.RemoveActionCommand.Execute(null);
            Assert.That(editor.SaveAs(), Is.True);
            Assert.That(editor.DisplayName, Is.EqualTo("mine.animpack"));
            Assert.That(editor.HasUnsavedChanges, Is.False);

            var project = _runner.PackFileService.GetEditablePack()!;
            _runner.PackFileService.RenameFile(project, editor.CurrentFile, "renamed.animpack");
            Assert.That(editor.DisplayName, Is.EqualTo("renamed.animpack"));

            editor.UndoCommand.Execute(null);
            Assert.That(editor.Save(), Is.True);
            var saved = _runner.PackFileService.FindFile(@"animations\renamed.animpack", project)!;
            Assert.That(AnimationPackSerializer.Load(saved.DataSource.ReadDataAsChunk(), "renamed.animpack").Files.Count(), Is.EqualTo(2), "Save writes the new file");
            Assert.That(_runner.PackFileService.FindFile(@"animations\mine.animpack", project), Is.Null);
            Assert.That(original.DataSource.ReadData(), Is.EqualTo(originalBytes), "and not the one it was made from");
        }

        [Test]
        public void Text_can_only_be_typed_in_a_file_that_shows_as_text()
        {
            var empty = (AnimPackViewModel)(_runner = new AppTestRunner()).CommandFactory.Create<OpenEditorCommand>().Execute(AnimationFragmentEditorPlugin.AnimationPackEditor);
            Assert.That(empty.SelectedItemViewModel.IsReadOnly, Is.True, "no AnimPack open");
            _runner.Dispose();

            var editor = Open();
            Assert.That(editor.SelectedItemViewModel.IsReadOnly, Is.True, "no file selected");

            var set = editor.AnimationPackItems.PossibleValues[0];
            editor.AnimationPackItems.SelectedItem = set;
            Assert.That(editor.SelectedItemViewModel.IsReadOnly, Is.False);
            Assert.That(editor.SelectedItemViewModel.SaveCommand, Is.Not.Null);

            editor.AnimationPackItems.SelectedItem = new UnknownAnimFile("matched.bin", [1, 2, 3]);
            Assert.That(editor.SelectedItemViewModel.IsReadOnly, Is.True, "a red file");

            ((AnimationBinWh3)set).TableVersion = 99;
            editor.AnimationPackItems.SelectedItem = set;
            Assert.That(editor.SelectedItemViewModel.IsReadOnly, Is.True, "a file that can't be shown");
            Assert.That(editor.SelectedItemViewModel.SaveCommand, Is.Null);

            var textBox = new Mock<ITextEditor>();
            editor.SelectedItemViewModel.SetEditor(textBox.Object);
            textBox.Verify(x => x.SetReadOnly(true), Times.Once);
        }

        [Test]
        public void Copy_full_path_is_greyed_out_until_a_file_is_selected()
        {
            var editor = Open();
            var copyFullPath = editor.CopyFullPathActionCommand;
            var heard = new List<bool>();
            copyFullPath.CanExecuteChanged += (_, _) => heard.Add(copyFullPath.CanExecute(null));
            Assert.That(copyFullPath.CanExecute(null), Is.False);

            editor.AnimationPackItems.SelectedItem = editor.AnimationPackItems.PossibleValues[0];
            editor.AnimationPackItems.SelectedItem = null;

            Assert.That(heard, Is.EqualTo(new[] { true, false }));
        }
    }
}
