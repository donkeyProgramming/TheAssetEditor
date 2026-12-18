using Moq;
using Shared.Core.Editors;

namespace Shared.CoreTest.Editors
{
    class EditorNewFileServiceTests
    {
        static readonly EditorId Maker = new("Maker_Editor");

        class NewFileEditor(Func<bool> newFile) : INewFileEditor
        {
            public string DisplayName { get; set; } = "Maker";
            public bool NewFile() => newFile();
            public void Close() { }
        }

        class Viewer : IEditor
        {
            public string DisplayName { get; set; } = "Viewer";
            public void Close() { }
        }

        static (EditorNewFileService Service, Mock<IEditorManager> Tabs) Create(IEditor editor, IEditor? current = null)
        {
            var tabs = new Mock<IEditorManager>();
            tabs.Setup(x => x.Create(Maker, null)).Returns(editor);
            tabs.Setup(x => x.GetCurrentEditor()).Returns(current);
            var database = new Mock<IEditorDatabase>();
            database.Setup(x => x.GetEditorInfos()).Returns(
            [
                new EditorInfo(new EditorId("Viewer_Editor"), "Viewer", typeof(object), typeof(Viewer)),
                new EditorInfo(Maker, "Maker", typeof(object), typeof(NewFileEditor)),
            ]);
            return (new EditorNewFileService(tabs.Object, database.Object), tabs);
        }

        [Test]
        public void Only_editors_that_can_make_a_file_are_listed()
        {
            var (service, _) = Create(new NewFileEditor(() => true));

            Assert.That(service.Editors.Select(x => x.Id), Is.EqualTo(new[] { Maker }));
        }

        [Test]
        public void A_new_file_keeps_its_tab()
        {
            var editor = new NewFileEditor(() => true);
            var (service, tabs) = Create(editor, new Viewer());

            service.NewFile(Maker);

            tabs.Verify(x => x.CloseEditor(It.IsAny<IEditor>()), Times.Never);
            tabs.Verify(x => x.SetEditorAsCurrent(It.IsAny<IEditor>()), Times.Never);
        }

        [Test]
        public void Cancelling_closes_the_tab_and_goes_back_to_the_one_before()
        {
            var editor = new NewFileEditor(() => false);
            var viewer = new Viewer();
            var (service, tabs) = Create(editor, viewer);

            service.NewFile(Maker);

            tabs.Verify(x => x.CloseEditor(editor), Times.Once);
            tabs.Verify(x => x.SetEditorAsCurrent(viewer), Times.Once);
        }

        [Test]
        public void An_error_closes_the_tab_and_reaches_the_caller()
        {
            var editor = new NewFileEditor(() => throw new InvalidOperationException("no"));
            var (service, tabs) = Create(editor);

            Assert.That(() => service.NewFile(Maker), Throws.InvalidOperationException);

            tabs.Verify(x => x.CloseEditor(editor), Times.Once);
        }
    }
}
