using Editors.AnimationMeta;
using Editors.AnimationMeta.Presentation;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.AnimationMeta.Definitions;
using Shared.GameFormats.AnimationMeta.Parsing;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.AnimationMeta
{
    public class MetaDataEditorViewModelTests
    {
        [Test]
        public void MetaDataEditor_OpenAndVerify()
        {
            var packFile = PathHelper.GetDataFile("Throt.pack");

            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(packFile, true);

            var filePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";
            var metaPackFile = runner.PackFileService.FindFile(filePath);
            var editor = runner.CommandFactory
                .Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(metaPackFile!, MetaEditorPlugin.MetaEditor);
          
            Assert.That(editor.ParsedFile, Is.Not.Null);
            Assert.That(editor.ParsedFile.Attributes.Count, Is.EqualTo(7));
            Assert.That(editor.ParsedFile.Attributes[0], Is.InstanceOf<AnimatedProp_v14>());
            Assert.That(editor.ParsedFile.Attributes[4], Is.InstanceOf<SplashAttack_v10>());

            editor.SaveActionCommand.Execute(null);

            var savedFile = runner.PackFileService.FindFile(filePath, outputPackFile);
            Assert.That(savedFile, Is.Not.Null);
        }


        [Test]
        public void MetaDataEditor_OpenModifyAndSave()
        {
            var packFile = PathHelper.GetDataFile("Throt.pack");

            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(packFile, true);

            var filePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";
            var metaPackFile = runner.PackFileService.FindFile(filePath);
            var editor = runner.CommandFactory
                .Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(metaPackFile!, MetaEditorPlugin.MetaEditor);

            Assert.That(editor.ParsedFile, Is.Not.Null);


            //SplashAttack_v10 - Filter - string
            var strValue = "customstr";
            editor.Tags[4].Variables[3].ValueAsString = strValue;

            //SplashAttack_v10 - AoeShape - int
            var intValue = 8;
            editor.Tags[4].Variables[5].ValueAsString = intValue.ToString();

            //SplashAttack_v10 - EndPosition - Vector 3
            var vectorValue = 120;
            (editor.Tags[4].Variables[7] as VectorAttributeViewModel)!.Value.X.Value = vectorValue;

            Assert.That(editor.HasUnsavedChanges, Is.True);
            editor.SaveActionCommand.Execute(null);
            Assert.That(editor.HasUnsavedChanges, Is.False);

            var savedFile = runner.PackFileService.FindFile(filePath, outputPackFile);
            Assert.That(savedFile, Is.Not.Null);

            // Reload the file and verify
            var parser = runner.GetRequiredServiceInCurrentEditorScope<MetaDataFileParser>();
            var parsedFile = parser.ParseFile(savedFile);
            Assert.That(parsedFile, Is.Not.Null);

            var splashAttack = parsedFile.Attributes[4] as SplashAttack_v10;
            Assert.That(splashAttack, Is.Not.Null);
            Assert.That(splashAttack.Filter, Is.EqualTo(strValue));
            Assert.That(splashAttack.AoeShape, Is.EqualTo(intValue));
            Assert.That(splashAttack.EndPosition.X, Is.EqualTo(vectorValue));
        }

        [Test]
        public void MetaDataEditor_DeleteAndSave()
        {
            var packFile = PathHelper.GetDataFile("Throt.pack");

            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(packFile, true);

            var filePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";
            var metaPackFile = runner.PackFileService.FindFile(filePath);
            var editor = runner.CommandFactory
                .Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(metaPackFile!, MetaEditorPlugin.MetaEditor);

            Assert.That(editor.ParsedFile, Is.Not.Null);
            var initialCount = editor.Tags.Count;
            Assert.That(initialCount, Is.GreaterThan(0));

            // Select last tag and delete
            editor.Tags.Last().IsSelected = true;
            editor.DeleteActionCommand.Execute(null);

            Assert.That(editor.Tags.Count, Is.EqualTo(initialCount - 1));

            editor.SaveActionCommand.Execute(null);

            var savedFile = runner.PackFileService.FindFile(filePath, outputPackFile);
            Assert.That(savedFile, Is.Not.Null);
           
            // Reload the file and verify
            var parser = runner.GetRequiredServiceInCurrentEditorScope<MetaDataFileParser>();
            var parsedFile = parser.ParseFile(savedFile);
            Assert.That(parsedFile, Is.Not.Null);
            Assert.That(parsedFile.Attributes.Count, Is.EqualTo(initialCount - 1));
        }

        [Test]
        public void MetaDataEditor_MoveUpAndSave()
        {
            var packFile = PathHelper.GetDataFile("Throt.pack");

            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(packFile, true);

            var filePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";
            var metaPackFile = runner.PackFileService.FindFile(filePath);
            var editor = runner.CommandFactory
                .Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(metaPackFile!, MetaEditorPlugin.MetaEditor);

            Assert.That(editor.ParsedFile, Is.Not.Null);

            // Move the SplashAttack at index 4 up
            Assert.That(editor.ParsedFile.Attributes[4], Is.InstanceOf<SplashAttack_v10>(), "precondition");
            Assert.That(editor.ParsedFile.Attributes[3], Is.Not.InstanceOf<SplashAttack_v10>(), "precondition: the move is visible in the type");
            editor.Tags[4].IsSelected = true;
            editor.MoveUpActionCommand.Execute(null);

            editor.SaveActionCommand.Execute(null);

            var savedFile = runner.PackFileService.FindFile(filePath, outputPackFile);
            Assert.That(savedFile, Is.Not.Null);

            // Reload the file and verify
            var parser = runner.GetRequiredServiceInCurrentEditorScope<MetaDataFileParser>();
            var parsedFile = parser.ParseFile(savedFile);
            Assert.That(parsedFile, Is.Not.Null);
            Assert.That(parsedFile.Attributes[3], Is.InstanceOf<SplashAttack_v10>());
        }

        [Test]
        public void MetaDataEditor_CopyPaste_AddsNewTag()
        {
            var packFile = PathHelper.GetDataFile("Throt.pack");

            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(packFile, true);

            var filePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";
            var metaPackFile = runner.PackFileService.FindFile(filePath);
            var editor = runner.CommandFactory
                .Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(metaPackFile!, MetaEditorPlugin.MetaEditor);

            Assert.That(editor.ParsedFile, Is.Not.Null);

            var initialCount = editor.Tags.Count;
            Assert.That(initialCount, Is.GreaterThan(0));

            // Select a known tag (SplashAttack at index 4) and copy
            var indexToCopy = 4;
            var originalType = editor.ParsedFile.Attributes[indexToCopy].GetType();

            editor.Tags[indexToCopy].IsSelected = true;
            editor.CopyActionCommand.Execute(null);

            // Paste
            editor.PasteActionCommand.Execute(null);

            // View should be updated
            Assert.That(editor.Tags.Count, Is.EqualTo(initialCount + 1));
            Assert.That(editor.ParsedFile.Attributes.Count, Is.EqualTo(initialCount + 1));

            var pasted = editor.ParsedFile.Attributes.Last();
            Assert.That(pasted, Is.InstanceOf(originalType));
        }

        [Test]
        public void MetaDataEditor_CopyPaste_EditPastedTagAndSave_UsesEditedValues()
        {
            var packFile = PathHelper.GetDataFile("Throt.pack");

            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(packFile, true);

            var filePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";
            var metaPackFile = runner.PackFileService.FindFile(filePath);
            var editor = runner.CommandFactory
                .Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(metaPackFile!, MetaEditorPlugin.MetaEditor);

            Assert.That(editor.ParsedFile, Is.Not.Null);

            var sourceIndex = 4;
            editor.Tags[sourceIndex].IsSelected = true;
            editor.CopyActionCommand.Execute(null);
            editor.PasteActionCommand.Execute(null);

            var pastedIndex = editor.Tags.Count - 1;
            Assert.That(editor.ParsedFile.Attributes[pastedIndex], Is.InstanceOf<SplashAttack_v10>());

            // Edit the pasted tag values, not the original source tag.
            var editedFilter = "edited_after_paste";
            var editedAoeShape = 13;
            var editedEndPositionX = 777;

            editor.Tags[pastedIndex].Variables[3].ValueAsString = editedFilter;
            editor.Tags[pastedIndex].Variables[5].ValueAsString = editedAoeShape.ToString();
            (editor.Tags[pastedIndex].Variables[7] as VectorAttributeViewModel)!.Value.X.Value = editedEndPositionX;

            editor.SaveActionCommand.Execute(null);

            var savedFile = runner.PackFileService.FindFile(filePath, outputPackFile);
            Assert.That(savedFile, Is.Not.Null);

            var parser = runner.GetRequiredServiceInCurrentEditorScope<MetaDataFileParser>();
            var parsedFile = parser.ParseFile(savedFile);
            Assert.That(parsedFile, Is.Not.Null);

            var pastedSplashAttack = parsedFile.Attributes[pastedIndex] as SplashAttack_v10;
            Assert.That(pastedSplashAttack, Is.Not.Null);
            Assert.That(pastedSplashAttack.Filter, Is.EqualTo(editedFilter));
            Assert.That(pastedSplashAttack.AoeShape, Is.EqualTo(editedAoeShape));
            Assert.That(pastedSplashAttack.EndPosition.X, Is.EqualTo(editedEndPositionX));
        }

        [Test]
        public void Each_paste_adds_entries_of_its_own()
        {
            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true);
            var file = runner.PackFileService.FindFile(@"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta")!;
            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute<MetaDataEditorViewModel>(file, MetaEditorPlugin.MetaEditor);
            var copied = editor.Tags[4].Variables[3].ValueAsString;
            editor.Tags[4].IsSelected = true;
            editor.CopyActionCommand.Execute(null);

            editor.PasteActionCommand.Execute(null);
            editor.Tags.Last().Variables[3].ValueAsString = "edited";
            editor.PasteActionCommand.Execute(null);

            Assert.That(editor.Tags.Last().Variables[3].ValueAsString, Is.EqualTo(copied), "pasted after the edit");
            editor.Tags.Last().Variables[3].ValueAsString = "another";
            Assert.That(editor.Tags[^2].Variables[3].ValueAsString, Is.EqualTo("edited"));
        }

        [Test]
        public void With_no_file_open_there_is_nothing_to_add_to_or_save()
        {
            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true);
            var file = runner.PackFileService.FindFile(@"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta")!;
            var open = runner.CommandFactory.Create<OpenEditorCommand>().Execute<MetaDataEditorViewModel>(file, MetaEditorPlugin.MetaEditor);
            open.Tags[4].IsSelected = true;
            open.CopyActionCommand.Execute(null);

            var editor = (MetaDataEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(MetaEditorPlugin.MetaEditor);
            var checks = 0;
            editor.NewActionCommand.CanExecuteChanged += (_, _) => checks++;
            Assert.That(editor.NewActionCommand.CanExecute(null), Is.False);
            Assert.That(editor.PasteActionCommand.CanExecute(null), Is.False);
            Assert.That(editor.SaveActionCommand.CanExecute(null), Is.False);
            Assert.That(editor.Save(), Is.False);

            editor.LoadFile(file);

            Assert.That(checks, Is.EqualTo(1));
            Assert.That(editor.NewActionCommand.CanExecute(null), Is.True);
            Assert.That(editor.PasteActionCommand.CanExecute(null), Is.True);
            editor.PasteActionCommand.Execute(null);
            Assert.That(editor.Tags, Has.Count.EqualTo(open.Tags.Count + 1));
        }

        [TestCase("gone.anm.meta")]
        [TestCase("gone.snd.meta")]
        [TestCase("gone.meta")]
        public void Saving_a_deleted_file_under_a_new_name_keeps_its_kind(string name)
        {
            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            var outputPackFile = runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true);
            var original = runner.PackFileService.FindFile(@"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta")!;
            var editor = (MetaDataEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(MetaEditorPlugin.MetaEditor);
            editor.LoadFile(PackFile.CreateFromBytes(name, original.DataSource.ReadData()));
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, @"animations\mod\attack"));

            Assert.That(editor.Save(), Is.True);

            var saved = name.Replace("gone", "attack");
            Assert.That(editor.DisplayName, Is.EqualTo(saved));
            Assert.That(runner.PackFileService.FindFile($@"animations\mod\{saved}", outputPackFile), Is.Not.Null);
        }
    }
}
