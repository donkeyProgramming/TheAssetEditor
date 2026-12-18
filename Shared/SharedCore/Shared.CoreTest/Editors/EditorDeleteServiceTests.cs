using Moq;
using Shared.Core.Editors;

namespace Shared.CoreTest.Editors
{
    class EditorDeleteServiceTests
    {
        [Test]
        public void Delete_acts_only_on_the_tab_selected_when_it_runs()
        {
            var first = new Mock<IDeleteEditor>();
            var second = new Mock<IDeleteEditor>();
            first.SetupGet(x => x.CanDelete).Returns(true);
            second.SetupGet(x => x.CanDelete).Returns(true);
            var selected = first.Object;
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(() => selected);
            var service = new EditorDeleteService(new EditFocus(editorManager.Object));

            Assert.That(service.CanDelete, Is.True);
            selected = second.Object;
            service.Delete();

            first.Verify(x => x.Delete(), Times.Never);
            second.Verify(x => x.Delete(), Times.Once);
        }

        [Test]
        public void Delete_checks_again_in_case_the_selection_was_cleared()
        {
            var editor = new Mock<IDeleteEditor>();
            editor.SetupGet(x => x.CanDelete).Returns(true);
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor.Object);
            var service = new EditorDeleteService(new EditFocus(editorManager.Object));

            Assert.That(service.CanDelete, Is.True);
            editor.SetupGet(x => x.CanDelete).Returns(false);
            service.Delete();

            editor.Verify(x => x.Delete(), Times.Never);
            Assert.That(service.CanDelete, Is.False);
        }

        [Test]
        public void Delete_does_nothing_without_a_tab_that_supports_it()
        {
            var editorManager = new Mock<IEditorManager>();
            var service = new EditorDeleteService(new EditFocus(editorManager.Object));
            foreach (var editor in new IEditor?[] { null, Mock.Of<IEditor>() })
            {
                editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor);

                Assert.That(service.CanDelete, Is.False);
                Assert.That(service.Delete, Throws.Nothing);
            }
        }
    }
}
