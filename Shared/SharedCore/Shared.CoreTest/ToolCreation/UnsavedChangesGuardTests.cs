using Moq;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.ToolCreation
{
    class UnsavedChangesGuardTests
    {
        class SaveableEditor : IEditorInterface, ISaveableEditor
        {
            public string DisplayName { get; set; } = "a.bmd";
            public bool HasUnsavedChanges { get; set; }
            public bool Save() => true;
            public void Close() { }
        }

        [TestCase(false, ShowMessageBoxResult.Cancel, true, 0)]
        [TestCase(true, ShowMessageBoxResult.Cancel, false, 1)]
        [TestCase(true, ShowMessageBoxResult.OK, true, 1)]
        public void MayReplace_AsksOnlyWhenThereIsSomethingToLose(bool unsaved, ShowMessageBoxResult answer, bool expected, int questions)
        {
            var dialogs = new Mock<IMessageDialogs>();
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(answer);
            var guard = new UnsavedChangesGuard(dialogs.Object, new LocalizationManager());

            Assert.That(guard.MayReplace(new SaveableEditor { HasUnsavedChanges = unsaved }), Is.EqualTo(expected));
            dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(questions));
        }
    }
}
