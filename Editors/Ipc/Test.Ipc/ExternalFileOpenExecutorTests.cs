using Editors.Ipc;
using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;

namespace Test.Ipc
{
    public class ExternalFileOpenExecutorTests
    {
        [TestCase("arb_base_elephant_1.wsmodel", true)]
        [TestCase("arb_base_elephant.variantmeshdefinition", true)]
        [TestCase("arb_base_elephant.rigid_model_v2", false)]
        public void ShouldOpenInImportEditor(string fileName, bool expected)
        {
            var file = PackFile.CreateFromBytes(fileName, []);

            Assert.That(ExternalFileOpenExecutor.ShouldOpenInImportEditor(file), Is.EqualTo(expected));
        }

        [Test]
        public void TryImportIntoOpenEditor_ImportsIntoTheLastOpenEditorThatAcceptsTheFile()
        {
            var file = PackFile.CreateFromBytes("arb_base_elephant.rigid_model_v2", []);
            var first = new FakeImportEditor(canImport: true);
            var last = new FakeImportEditor(canImport: true);
            var refuses = new FakeImportEditor(canImport: false);
            var editorManager = CreateEditorManager(first, last, refuses, new Mock<IEditorInterface>().Object);

            var imported = CreateExecutor(editorManager.Object).TryImportIntoOpenEditor(file);

            Assert.That(imported, Is.True);
            Assert.That(first.Imported, Is.Empty);
            Assert.That(last.Imported, Is.EqualTo(new[] { file }));
            Assert.That(refuses.Imported, Is.Empty);
            editorManager.Verify(x => x.SetEditorAsCurrent(last), Times.Once);
        }

        [Test]
        public void TryImportIntoOpenEditor_ReturnsFalse_WhenNoOpenEditorAcceptsTheFile()
        {
            var file = PackFile.CreateFromBytes("something.anim", []);
            var refuses = new FakeImportEditor(canImport: false);
            var editorManager = CreateEditorManager(refuses, new Mock<IEditorInterface>().Object);

            var imported = CreateExecutor(editorManager.Object).TryImportIntoOpenEditor(file);

            Assert.That(imported, Is.False);
            editorManager.Verify(x => x.SetEditorAsCurrent(It.IsAny<IEditorInterface>()), Times.Never);
        }

        [Test]
        public void FindImportEditor_ReturnsTheEditorThatAcceptsImportsForTheExtension()
        {
            var importEditor = new EditorInfo(new EditorId("Import_Editor"), "Import", typeof(object), typeof(FakeImportEditor));
            importEditor.Extensions.Add(new EditorInfo.ExtensionInfo(".wsmodel", 0));
            var textEditor = new EditorInfo(new EditorId("Text_Editor"), "Text", typeof(object), typeof(IEditorInterface));
            textEditor.Extensions.Add(new EditorInfo.ExtensionInfo(".wsmodel", 10));
            var executor = CreateExecutor(CreateEditorManager().Object, textEditor, importEditor);

            Assert.That(executor.FindImportEditor(PackFile.CreateFromBytes("a.wsmodel", [])), Is.EqualTo(new EditorId("Import_Editor")));
            Assert.That(executor.FindImportEditor(PackFile.CreateFromBytes("a.variantmeshdefinition", [])), Is.Null);
        }

        static Mock<IEditorManager> CreateEditorManager(params IEditorInterface[] editors)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetAllEditors()).Returns(editors.ToList());
            return editorManager;
        }

        static ExternalFileOpenExecutor CreateExecutor(IEditorManager editorManager, params EditorInfo[] editorInfos)
        {
            var editorDatabase = new Mock<IEditorDatabase>();
            editorDatabase.Setup(x => x.GetEditorInfos()).Returns(editorInfos.ToList());
            return new ExternalFileOpenExecutor(new Mock<IUiCommandFactory>().Object, editorManager, editorDatabase.Object);
        }

        class FakeImportEditor(bool canImport) : IEditorInterface, IAcceptsImportedFile
        {
            public List<PackFile> Imported { get; } = [];
            public string DisplayName { get; set; } = "Fake";
            public void Close() { }
            public bool CanImport(PackFile file) => canImport;
            public void Import(PackFile file) => Imported.Add(file);
        }
    }
}
