using System.Reflection;
using AssetEditor.Hosting;
using AssetEditor.Services;
using AssetEditor.ViewModels;
using Editors.AnimationFragmentEditor;
using Editors.AnimationFragmentEditor.AnimationPack;
using Editors.AnimationMeta;
using Editors.AnimationMeta.Presentation;
using Editors.KitbasherEditor;
using Editors.Shared.Core;
using Editors.Shared.Core.Editors.TextEditor;
using Editors.Twui;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.GameFormats.AnimationPack;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace E2EVerification
{
    public class EditorsMenuTests
    {
        static IEnumerable<EditorId> EditorsInTheMenu() => BuiltInEditors.EditorsMenu();

        [TestCaseSource(nameof(EditorsInTheMenu))]
        public void Opens_with_no_file_and_nothing_to_save_or_undo(EditorId editor)
        {
            using var runner = new AppTestRunner();
            runner.CreateCaContainer();
            runner.CreateOutputPack();
            var opened = runner.CommandFactory.Create<OpenEditorCommand>().Execute(editor);
            Assert.That(opened, Is.Not.Null);
            Assert.That(opened.DisplayName, Is.Not.Empty.And.Not.EqualTo("Not set"));

            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();
            Assert.That(runner.ServiceProvider.GetRequiredService<IEditorManager>().GetCurrentEditor(), Is.SameAs(opened));
            Assert.That((menuBar.SaveCurrentEditorCommand.CanExecute(null), menuBar.SaveCurrentEditorAsCommand.CanExecute(null)), Is.EqualTo((false, false)), "Save and Save As");
            Assert.That((menuBar.UndoCommand.CanExecute(null), menuBar.RedoCommand.CanExecute(null)), Is.EqualTo((false, false)), "Undo and Redo");
        }

        [Test]
        public void Every_editor_is_in_the_tools_menu()
        {
            using var runner = new AppTestRunner();
            var infos = runner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos();
            // File-type views that need a specific file, and the debug-only Twui editor
            var notInMenu = new EditorId[] { AnimationFragmentEditorPlugin.AnimTextEditor, AnimationFragmentEditorPlugin.InvBoneTextEditor, SharedEditorsPlugin.VariantMeshTextEditor, TwuiPlugin.TwuiEditor };
            var missing = infos.Where(x => !x.ShowInEditorsMenu && !notInMenu.Contains(x.Id)).Select(x => x.Id).ToList();
            Assert.That(missing, Is.Empty);
        }

        // The Editors menu and the "which editor?" dialog show MenuBar.Editors.<editor>, so a Chinese or French UI names
        // every editor in its own language, including the file-type views that only the dialog lists. It checks every
        // id the plugins declare, not just the registered editors, because Twui only registers under a debugger.
        [TestCase("en")]
        [TestCase("cn")]
        [TestCase("fr")]
        public void Every_editor_has_a_name_in_the_language_files(string language)
        {
            using var runner = new AppTestRunner();
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage(language);
            var declared = BuiltInPlugins.Load()
                .SelectMany(x => x.GetType().GetFields(BindingFlags.Public | BindingFlags.Static))
                .Where(x => x.FieldType == typeof(EditorId))
                .Select(x => (EditorId)x.GetValue(null)!)
                .ToList();
            Assert.That(declared, Has.Count.GreaterThan(20), "the built-in plugins' editors were found");

            var unnamed = declared.Select(EditorNames.LanguageKey).Where(key => localization.Get(key) == key).ToList();
            Assert.That(unnamed, Is.Empty);
        }

        static AssetEditorTestRunner RunnerPicking(string path)
        {
            var runner = new AppTestRunner();
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true);
            runner.PackFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>()))
                .Returns(() => new BrowseDialogResultFile(true, runner.PackFileService.FindFile(path)));
            return runner;
        }

        [Test]
        public void Meta_editor_opens_a_file()
        {
            const string path = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";
            using var runner = RunnerPicking(path);
            var editor = (MetaDataEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(MetaEditorPlugin.MetaEditor);

            editor.OpenActionCommand.Execute(null);

            Assert.That(editor.Tags, Has.Count.EqualTo(7), "the tags in that file in Throt.pack");
            Assert.That(editor.DisplayName, Is.EqualTo("hu17_whip_catcher_attack_05.anm.meta"));
        }

        [Test]
        public void Kitbash_loads_the_first_model_and_opens_the_next_in_a_new_tab()
        {
            using var runner = new AppTestRunner();
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Karl_and_celestialgeneral.pack"), false);
            var models = runner.PackFileService.FindAllWithExtention(".rigid_model_v2").Take(2).ToList();
            Assume.That(models, Has.Count.EqualTo(2));
            var picks = new Queue<PackFile>(models.Select(x => x.Pack));
            runner.PackFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>())).Returns(() => new BrowseDialogResultFile(true, picks.Dequeue()));
            var editors = (EditorManager)runner.ServiceProvider.GetRequiredService<IEditorManager>();
            var editor = (Editors.KitbasherEditor.Core.KitbasherViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor);
            var open = runner.GetRequiredServiceInCurrentEditorScope<Editors.KitbasherEditor.UiCommands.OpenModelCommand>();

            open.Execute();
            Assert.That(editor.CurrentFile, Is.SameAs(models[0].Pack));
            Assert.That(editor.DisplayName, Is.EqualTo(models[0].Pack.Name));
            var tabs = editors.CurrentEditorsList.Count;

            open.Execute();
            Assert.That(editor.CurrentFile, Is.SameAs(models[0].Pack), "the open tab keeps its model");
            Assert.That(editors.CurrentEditorsList, Has.Count.EqualTo(tabs + 1));
        }

        [Test]
        public void Text_editor_opens_a_file()
        {
            using var runner = new AppTestRunner();
            var pack = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("db", PackFile.CreateFromASCII("notes.xml", "<a/>"))]);
            runner.PackFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>()))
                .Returns(() => new BrowseDialogResultFile(true, runner.PackFileService.FindFile(@"db\notes.xml")));
            var editor = (TextEditorViewModel<DefaultTextConverter>)runner.CommandFactory.Create<OpenEditorCommand>().Execute(SharedEditorsPlugin.TextEditor);
            Assert.That(editor.Save(), Is.False, "nothing to save before a file is open");

            editor.OpenCommand.Execute(null);

            Assert.That(editor.Text, Is.EqualTo("<a/>"));
            Assert.That(editor.DisplayName, Is.EqualTo("notes.xml"));
        }

        [Test]
        public void Animation_pack_editor_opens_a_file()
        {
            using var runner = new AppTestRunner();
            var pack = runner.CreateOutputPack();
            var animPack = new AnimationPackFileDatabase(@"animations\database\battle\bin\test.animpack");
            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry(@"animations\database\battle\bin", PackFile.CreateFromBytes("test.animpack", AnimationPackSerializer.ConvertToBytes(animPack)))]);
            runner.PackFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>()))
                .Returns(() => new BrowseDialogResultFile(true, runner.PackFileService.FindFile(@"animations\database\battle\bin\test.animpack")));
            var editor = (AnimPackViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(AnimationFragmentEditorPlugin.AnimationPackEditor);

            editor.OpenActionCommand.Execute(null);

            Assert.That(editor.CurrentFile, Is.Not.Null);
            Assert.That(editor.DisplayName, Does.EndWith("test.animpack"));
        }
    }
}
