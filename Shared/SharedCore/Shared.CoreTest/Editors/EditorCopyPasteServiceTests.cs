using Moq;
using Shared.Core.Editors;

namespace Shared.CoreTest.Editors
{
    class EditorCopyPasteServiceTests
    {
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void Only_available_operations_run(bool canCopy, bool canPaste)
        {
            var editor = new Mock<ICopyPasteEditor>();
            editor.SetupGet(x => x.CanCopy).Returns(canCopy);
            editor.SetupGet(x => x.CanPaste).Returns(canPaste);
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor.Object);
            var service = new EditorCopyPasteService(new EditFocus(editorManager.Object));

            Assert.That((service.CanCopy, service.CanPaste), Is.EqualTo((canCopy, canPaste)));

            service.Copy();
            service.Paste();

            editor.Verify(x => x.Copy(), canCopy ? Times.Once() : Times.Never());
            editor.Verify(x => x.Paste(), canPaste ? Times.Once() : Times.Never());
        }

        [Test]
        public void Copy_and_Paste_follow_the_selected_tab()
        {
            var first = new Mock<ICopyPasteEditor>();
            var second = new Mock<ICopyPasteEditor>();
            foreach (var editor in new[] { first, second })
            {
                editor.SetupGet(x => x.CanCopy).Returns(true);
                editor.SetupGet(x => x.CanPaste).Returns(true);
            }
            var selected = first.Object;
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(() => selected);
            var service = new EditorCopyPasteService(new EditFocus(editorManager.Object));

            service.Copy();
            selected = second.Object;
            service.Paste();

            first.Verify(x => x.Copy(), Times.Once);
            first.Verify(x => x.Paste(), Times.Never);
            second.Verify(x => x.Copy(), Times.Never);
            second.Verify(x => x.Paste(), Times.Once);
        }

        [Test]
        public void Both_do_nothing_without_a_tab_that_supports_copy_and_paste()
        {
            var editorManager = new Mock<IEditorManager>();
            var service = new EditorCopyPasteService(new EditFocus(editorManager.Object));
            foreach (var editor in new IEditor?[] { null, Mock.Of<IEditor>() })
            {
                editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor);

                Assert.That((service.CanCopy, service.CanPaste), Is.EqualTo((false, false)));
                Assert.That(service.Copy, Throws.Nothing);
                Assert.That(service.Paste, Throws.Nothing);
            }
        }
    }
}
