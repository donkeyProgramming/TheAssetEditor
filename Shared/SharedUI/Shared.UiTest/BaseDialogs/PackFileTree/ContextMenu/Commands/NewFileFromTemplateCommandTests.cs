using System.Text;
using Moq;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class NewFileFromTemplateCommandTests : ContextMenuCommandTestBase
    {
        int _made;
        Mock<IStandardDialogs> _dialogs = null!;

        NewFileFromTemplateCommand Command(TreeNode node)
        {
            var template = new NewFileTemplate("hello", "Hello.NewFile", ".hello", "greeting", () =>
            {
                _made++;
                return Encoding.UTF8.GetBytes("hi");
            });
            var command = new NewFileFromTemplateCommand(template, _packFileService, _history, _dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);
            return command;
        }

        [SetUp]
        public void SetupDialogs()
        {
            _made = 0;
            _dialogs = new Mock<IStandardDialogs>();
        }

        void Answer(bool ok, string text) =>
            _dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(ok, text));

        (TreeNode Root, TreeNode Folder, TreeNode File) Tree()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var root = PackFileBrowser().Files.First();
            var folder = root.Children.Single();
            return (root, folder, folder.Children.Single());
        }

        [Test]
        public void It_is_offered_on_folders_and_packs_that_can_be_edited_only()
        {
            var (root, folder, file) = Tree();
            Assert.That(Command(root).ShouldAdd(root), Is.True);
            Assert.That(Command(folder).ShouldAdd(folder), Is.True);
            Assert.That(Command(file).ShouldAdd(file), Is.False);

            AddPackFiles(true, "ca.pack", "c:\\ca.pack", ["rootfolder\\file.txt"]);
            var caRoot = PackFileBrowser().Files.Single(x => x.Owner.IsCaPackFile);
            Assert.That(Command(caRoot).ShouldAdd(caRoot), Is.False);
        }

        [Test]
        public void It_suggests_the_default_name_and_makes_the_file_in_the_folder()
        {
            var (_, folder, _) = Tree();
            Answer(true, "hello_there");

            Command(folder).Execute();

            _dialogs.Verify(x => x.ShowTextInputDialog(It.IsAny<string>(), "greeting.hello"));
            var made = _packFileService.FindFile("rootfolder\\hello_there.hello");
            Assert.That(made, Is.Not.Null);
            Assert.That(Encoding.UTF8.GetString(made!.DataSource.ReadData()), Is.EqualTo("hi"));

            _history.Undo();
            Assert.That(_packFileService.FindFile("rootfolder\\hello_there.hello"), Is.Null);
        }

        [Test]
        public void A_name_with_the_extension_keeps_it_and_the_pack_root_works()
        {
            var (root, _, _) = Tree();
            Answer(true, " top.HELLO ");

            Command(root).Execute();

            Assert.That(_packFileService.FindFile("top.HELLO"), Is.Not.Null);
        }

        [Test]
        public void A_taken_name_is_refused()
        {
            var (_, folder, _) = Tree();
            Answer(true, "file.txt");
            var command = new NewFileFromTemplateCommand(new NewFileTemplate("t", "T", ".txt", "x", () => { _made++; return []; }),
                _packFileService, _history, _dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(folder);

            command.Execute();

            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            Assert.That(_made, Is.Zero);
        }

        [TestCase("a/b")]
        [TestCase("a\\b")]
        [TestCase("a:b")]
        public void A_name_that_is_not_a_file_name_is_refused(string name)
        {
            var (_, folder, _) = Tree();
            Answer(true, name);

            Command(folder).Execute();

            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            Assert.That(_made, Is.Zero);
        }

        [TestCase(false, "named")]
        [TestCase(true, " ")]
        public void Cancelling_makes_nothing(bool ok, string text)
        {
            var (_, folder, _) = Tree();
            Answer(ok, text);

            Command(folder).Execute();

            Assert.That(_made, Is.Zero);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
    }
}
