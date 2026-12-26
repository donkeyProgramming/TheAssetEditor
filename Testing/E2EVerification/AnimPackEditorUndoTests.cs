using Editors.AnimationFragmentEditor;
using Editors.AnimationFragmentEditor.AnimationPack;
using Editors.Shared.Core.Editors.TextEditor;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.Animation;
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

        AnimPackViewModel Open() => Open("first_set", "second_set");

        AnimPackViewModel Open(params string[] sets)
        {
            var pack = new AnimationPackFileDatabase("animations/database/battle/bin/undo_test.animpack");
            foreach (var set in sets)
                pack.AddFile(Set(set));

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
            _runner.PackFileService.AddFilesToPack(_runner.PackFileService.GetActiveContainer()!, [new NewPackFileEntry("animations", broken)]);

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

        static AnimationBinWh3 SetNamed(AnimPackViewModel editor, string name) =>
            (AnimationBinWh3)editor.AnimationPackItems.PossibleValues.Single(x => x.FileName.EndsWith($"{name}.bin"));

        static void Type(AnimPackViewModel editor, IAnimationPackFile file, string oldText, string newText)
        {
            editor.AnimationPackItems.SelectedItem = file;
            Assert.That(editor.SelectedItemViewModel.Text, Does.Contain(oldText));
            editor.SelectedItemViewModel.Text = editor.SelectedItemViewModel.Text.Replace(oldText, newText);
        }

        static void TypeMount(AnimPackViewModel editor, string name, string mount) => Type(editor, SetNamed(editor, name), "<MountBin />", $"<MountBin>{mount}</MountBin>");

        Dictionary<string, AnimationBinWh3> SavedSets(AnimPackViewModel editor) =>
            AnimationPackSerializer.Load(editor.CurrentFile.DataSource.ReadDataAsChunk(), "saved.animpack").Files.Cast<AnimationBinWh3>().ToDictionary(x => x.Name);

        // With the skeleton and graph that a set is refused without
        AnimPackViewModel OpenForSaving()
        {
            var editor = Open("first_set", "second_set", "third_set");
            var skeleton = new AnimationFile { Bones = [] };
            skeleton.Header.Version = 7;
            skeleton.Header.SkeletonName = "humanoid01";
            skeleton.AnimationParts.Add(new AnimationFile.AnimationPart());
            _runner.PackFileService.AddFilesToPack(_runner.PackFileService.GetActiveContainer()!,
            [
                new NewPackFileEntry("animations/skeletons", PackFile.CreateFromBytes("humanoid01.anim", AnimationFile.ConvertToBytes(skeleton))),
                new NewPackFileEntry("animations/locomotion_graphs", PackFile.CreateFromBytes("entity_locomotion_graph.xml", [1])),
            ]);
            return editor;
        }

        [Test]
        public void One_save_writes_what_is_typed_in_every_file()
        {
            var editor = OpenForSaving();
            var untouched = SetNamed(editor, "third_set").ToByteArray();

            TypeMount(editor, "first_set", "horse");
            TypeMount(editor, "second_set", "wolf");
            editor.AnimationPackItems.SelectedItem = SetNamed(editor, "third_set");

            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(editor.AnimationPackItems.PossibleValues.Select(x => x.IsChanged.Value), Is.EqualTo(new[] { true, true, false }));
            editor.AnimationPackItems.SelectedItem = SetNamed(editor, "first_set");
            Assert.That(editor.SelectedItemViewModel.Text, Does.Contain("<MountBin>horse</MountBin>"), "picking another file keeps what was typed");

            Assert.That(editor.Save(), Is.True);

            var saved = SavedSets(editor);
            Assert.That((saved["first_set"].MountBin, saved["second_set"].MountBin), Is.EqualTo(("horse", "wolf")));
            Assert.That(saved["third_set"].ToByteArray(), Is.EqualTo(untouched));
            Assert.That(editor.HasUnsavedChanges, Is.False);
            Assert.That(editor.AnimationPackItems.PossibleValues.Any(x => x.IsChanged.Value), Is.False);
            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);

            editor.Undo();
            Assert.That(editor.AnimationPackItems.PossibleValues.Cast<AnimationBinWh3>().Select(x => x.MountBin), Is.All.Empty, "one step for the whole save");
            Assert.That(editor.SelectedItemViewModel.Text, Does.Contain("<MountBin />"));
            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(editor.CanUndo, Is.False);

            editor.Redo();
            Assert.That(SetNamed(editor, "second_set").MountBin, Is.EqualTo("wolf"));
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void An_error_in_one_file_selects_it_and_saves_nothing()
        {
            var editor = OpenForSaving();
            var before = editor.CurrentFile.DataSource.ReadData();
            TypeMount(editor, "first_set", "horse");
            Type(editor, SetNamed(editor, "second_set"), "</Bin>", "");
            editor.AnimationPackItems.Filter = "first_set";
            editor.AnimationPackItems.SelectedItem = SetNamed(editor, "first_set");

            Assert.That(editor.Save(), Is.False);

            Assert.That(editor.AnimationPackItems.SelectedItem, Is.SameAs(SetNamed(editor, "second_set")));
            Assert.That(editor.AnimationPackItems.Values, Does.Contain(editor.AnimationPackItems.SelectedItem), "the filter no longer hides it");
            Assert.That(editor.CurrentFile.DataSource.ReadData(), Is.EqualTo(before));
            Assert.That(SetNamed(editor, "first_set").MountBin, Is.Empty);
            Assert.That(editor.HasUnsavedChanges, Is.True);
            _runner.Dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);

            editor.AnimationPackItems.SelectedItem = SetNamed(editor, "first_set");
            Assert.That(editor.SelectedItemViewModel.Text, Does.Contain("horse"));
        }

        [Test]
        public void A_cancelled_save_leaves_everything_as_it_was_typed()
        {
            var editor = OpenForSaving();
            TypeMount(editor, "first_set", "horse");
            TypeMount(editor, "second_set", "wolf");
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(false, null, null));

            Assert.That(editor.SaveAs(), Is.False);

            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(editor.CanUndo, Is.False, "no step was recorded");
            Assert.That(editor.AnimationPackItems.PossibleValues.Cast<AnimationBinWh3>().Select(x => x.MountBin), Is.All.Empty);
            foreach (var (name, mount) in new[] { ("first_set", "horse"), ("second_set", "wolf") })
            {
                editor.AnimationPackItems.SelectedItem = SetNamed(editor, name);
                Assert.That(editor.SelectedItemViewModel.Text, Does.Contain(mount));
            }
        }

        [Test]
        public void Typed_text_stays_with_its_file_through_undo_and_redo()
        {
            var editor = OpenForSaving();
            var (first, second, third) = (SetNamed(editor, "first_set"), SetNamed(editor, "second_set"), SetNamed(editor, "third_set"));
            TypeMount(editor, "second_set", "wolf");
            TypeMount(editor, "third_set", "bear");

            // What Rename does after asking for the name, which opens a window
            editor.AnimationPackItems.SelectedItem = third;
            third.FileName = "animations/database/battle/bin/renamed.bin";
            editor.PackEdited();
            editor.AnimationPackItems.SelectedItem = first;
            editor.RemoveActionCommand.Execute(null);
            editor.AnimationPackItems.SelectedItem = second;
            editor.RemoveActionCommand.Execute(null);
            Assert.That(editor.AnimationPackItems.PossibleValues, Is.EqualTo(new[] { third }));

            void AssertTyped(IAnimationPackFile file, string mount)
            {
                editor.AnimationPackItems.SelectedItem = file;
                Assert.That(editor.SelectedItemViewModel.Text, Does.Contain($"<MountBin>{mount}</MountBin>"));
                Assert.That(file.IsChanged.Value, Is.True);
            }

            AssertTyped(third, "bear");
            editor.Undo();
            AssertTyped(second, "wolf");
            editor.Undo();
            editor.Undo();
            Assert.That(editor.AnimationPackItems.PossibleValues, Is.EqualTo(new[] { first, second, third }));
            Assert.That(third.FileName, Does.EndWith("third_set.bin"));
            Assert.That(first.IsChanged.Value, Is.False);
            AssertTyped(third, "bear");

            editor.Redo();
            Assert.That(third.FileName, Does.EndWith("renamed.bin"));
            AssertTyped(third, "bear");
            editor.Redo();
            editor.Redo();
            Assert.That(editor.AnimationPackItems.PossibleValues, Is.EqualTo(new[] { third }));
        }

        [Test]
        public void Text_typed_in_a_removed_file_isnt_saved_or_unsaved()
        {
            var editor = OpenForSaving();
            Type(editor, SetNamed(editor, "first_set"), "</Bin>", "");
            editor.RemoveActionCommand.Execute(null);

            Assert.That(editor.Save(), Is.True);
            Assert.That(editor.HasUnsavedChanges, Is.False);
            Assert.That(SavedSets(editor).Keys, Is.EqualTo(new[] { "second_set", "third_set" }));
        }

        [Test]
        public void Typing_after_a_save_is_kept_when_the_save_is_undone()
        {
            var editor = OpenForSaving();
            TypeMount(editor, "first_set", "horse");
            Assert.That(editor.Save(), Is.True);
            Type(editor, SetNamed(editor, "first_set"), "horse", "donkey");

            editor.Undo();

            Assert.That(SetNamed(editor, "first_set").MountBin, Is.Empty);
            Assert.That(editor.SelectedItemViewModel.Text, Does.Contain("donkey"));
            Assert.That(editor.Save(), Is.True);
            Assert.That(SavedSets(editor)["first_set"].MountBin, Is.EqualTo("donkey"));
        }

        [Test]
        public void Undo_and_redo_take_the_typing_before_the_AnimPacks_own_steps()
        {
            var editor = Open();
            editor.AnimationPackItems.SelectedItem = editor.AnimationPackItems.PossibleValues[0];
            editor.RemoveActionCommand.Execute(null);
            editor.AnimationPackItems.SelectedItem = editor.AnimationPackItems.PossibleValues[0];
            var (canUndo, canRedo) = (true, false);
            var textBox = new Mock<ITextEditor>();
            textBox.Setup(x => x.CanUndo).Returns(() => canUndo);
            textBox.Setup(x => x.CanRedo).Returns(() => canRedo);
            editor.SelectedItemViewModel.SetEditor(textBox.Object);

            editor.Undo();
            textBox.Verify(x => x.Undo(), Times.Once);
            Assert.That(editor.AnimationPackItems.PossibleValues, Has.Count.EqualTo(1));

            (canUndo, canRedo) = (false, true);
            editor.Redo();
            textBox.Verify(x => x.Redo(), Times.Once);

            canRedo = false;
            editor.Undo();
            textBox.Verify(x => x.Undo(), Times.Once);
            Assert.That(editor.AnimationPackItems.PossibleValues, Has.Count.EqualTo(2));
        }

        [Test]
        public void One_window_lists_what_a_save_found_in_every_file()
        {
            var editor = OpenForSaving();
            ErrorList? shown = null;
            _runner.Dialogs.Setup(x => x.ShowErrorViewDialog(It.IsAny<string>(), It.IsAny<ErrorList>(), false)).Callback((string _, ErrorList problems, bool _) => shown = problems);
            foreach (var name in new[] { "first_set", "second_set" })
                Type(editor, SetNamed(editor, name), "</GeneralBinData>", "</GeneralBinData><Animation Slot=\"STAND\" WeaponBone=\"True, False, False, False, False, False\" />");

            Assert.That(editor.Save(), Is.True);

            _runner.Dialogs.Verify(x => x.ShowErrorViewDialog(It.IsAny<string>(), It.IsAny<ErrorList>(), false), Times.Once);
            Assert.That(shown!.Errors.Select(x => x.ItemName), Is.EqualTo(new[] { "first_set.bin: STAND", "second_set.bin: STAND" }), "a slot with no animations");
        }

        [TestCase("WeaponBone=\"True\" Slot=\"STAND\"")]
        [TestCase("Slot=\"STAND\"")]
        [TestCase("WeaponBone=\"True, False, False, False, False, False\"")]
        public void An_animation_with_a_missing_or_wrong_value_is_refused(string attributes)
        {
            var editor = OpenForSaving();
            Type(editor, SetNamed(editor, "first_set"), "</GeneralBinData>", $"</GeneralBinData><Animation {attributes}><Instance /></Animation>");

            Assert.That(editor.Save(), Is.False);

            _runner.Dialogs.Verify(x => x.ShowErrorViewDialog(It.IsAny<string>(), It.Is<ErrorList>(y => y.Errors.Any(z => z.IsError)), false), Times.Once);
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

            var project = _runner.PackFileService.GetActiveContainer()!;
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

            editor.AnimationPackItems.SelectedItem = new UnknownAnimFile("matched.bin", [1, 2, 3]);
            Assert.That(editor.SelectedItemViewModel.IsReadOnly, Is.True, "a red file");

            ((AnimationBinWh3)set).TableVersion = 99;
            editor.AnimationPackItems.SelectedItem = set;
            Assert.That(editor.SelectedItemViewModel.IsReadOnly, Is.True, "a file that can't be shown");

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
