using Moq;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Shared.CoreTest.Editors
{
    public class EditorOpenFileServiceTests
    {
        readonly PackFile _file = PackFile.CreateFromBytes("a.txt", [1]);
        Mock<IEditorManager> _editorManager = null!;
        Mock<IEditorDatabase> _editorDatabase = null!;
        Mock<IPackFileDialogs> _packFileDialogs = null!;
        Mock<IMessageDialogs> _messageDialogs = null!;
        EditorOpenFileService _service = null!;

        [SetUp]
        public void Setup()
        {
            _editorManager = new Mock<IEditorManager>();
            _editorDatabase = new Mock<IEditorDatabase>();
            _packFileDialogs = new Mock<IPackFileDialogs>();
            _messageDialogs = new Mock<IMessageDialogs>();
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetFullPath(_file, null)).Returns(@"text\a.txt");
            _service = new EditorOpenFileService(_editorManager.Object, _editorDatabase.Object, packFileService.Object,
                _packFileDialogs.Object, _messageDialogs.Object, new LocalizationManager([], _messageDialogs.Object));
        }

        void Choose(bool result, PackFile? file) =>
            _packFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>())).Returns(new BrowseDialogResultFile(result, file!));

        [Test]
        public void Opens_the_chosen_file()
        {
            _editorDatabase.Setup(x => x.HasEditorFor(@"text\a.txt")).Returns(true);
            Choose(true, _file);

            _service.OpenFile();

            _packFileDialogs.Verify(x => x.DisplayBrowseDialog(It.Is<List<string>>(extensions => extensions.Count == 0)), "every type of file is offered");
            _editorManager.Verify(x => x.CreateFromFile(_file, null), Times.Once);
            _messageDialogs.VerifyNoOtherCalls();
        }

        [TestCase(false, TestName = "Cancelling_opens_nothing")]
        [TestCase(true, TestName = "Choosing_a_folder_opens_nothing")]
        public void Opens_nothing_without_a_file(bool result)
        {
            Choose(result, null);

            _service.OpenFile();

            _editorManager.VerifyNoOtherCalls();
            _messageDialogs.VerifyNoOtherCalls();
        }

        [Test]
        public void Says_so_when_no_editor_can_open_the_file()
        {
            _service.OpenFile(_file);

            _messageDialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            _editorManager.VerifyNoOtherCalls();
        }
    }
}
