using System.Windows.Threading;
using Moq;
using Shared.Core.Events;
using Shared.Core.Services;
using Test.TestingUtility.TestUtility;

namespace Shared.CoreTest.Events
{
    public class CommandManagerTests
    {
        class TestCommand : IAeUndoCommandCommand
        {
            public bool Fails { get; init; }
            public bool UndoFails { get; init; }
            public string HintText { get; init; } = "test";
            public bool IsMutation => true;
            public void Execute() => ThrowIf(Fails);
            public void Undo() => ThrowIf(UndoFails);
            static void ThrowIf(bool fails)
            {
                if (fails)
                    throw new InvalidOperationException("failed");
            }
        }

        Mock<IEventHub> _eventHub = null!;
        Mock<IStandardDialogs> _dialogs = null!;
        CommandManager _commands = null!;

        [SetUp]
        public void Setup()
        {
            _eventHub = new();
            _dialogs = new();
            _commands = new CommandManager(_eventHub.Object, MockScopedLogger.Create(), _dialogs.Object);
        }

        void VerifyErrorShown()
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            _dialogs.Verify(x => x.ShowExceptionWindow(It.IsAny<InvalidOperationException>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void ACommandThatFails_IsShown_AndNotKeptForUndo()
        {
            _commands.ExecuteCommand(new TestCommand { HintText = "first" });
            _eventHub.Invocations.Clear();

            _commands.ExecuteCommand(new TestCommand { HintText = "second", Fails = true });

            Assert.That(_commands.GetUndoHint(), Is.EqualTo("first"));
            _eventHub.Verify(x => x.Publish(It.IsAny<CommandStackChangedEvent>()), Times.Never, "nothing changed");
            VerifyErrorShown();
        }

        [Test]
        public void AnUndoThatFails_IsShown()
        {
            _commands.ExecuteCommand(new TestCommand { UndoFails = true });

            _commands.Undo();

            Assert.That(_commands.CanUndo(), Is.False);
            VerifyErrorShown();
        }
    }
}
