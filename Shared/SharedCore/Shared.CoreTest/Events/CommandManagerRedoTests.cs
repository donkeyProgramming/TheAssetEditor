using Moq;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.Events
{
    public class CommandManagerRedoTests
    {
        [Test]
        public void RegisteringAnAppliedCommandDoesNotExecuteItAndRedoCanBeUndoneAgain()
        {
            var events = new Mock<IEventHub>();
            var manager = new CommandManager(events.Object, new ScopedLogger(new ScopeToken()));
            var command = new RedoCommand { Value = 1 };

            Assert.That(manager.TryRegisterApplied(command, hasChanges: true), Is.True);
            Assert.That(command.Executions, Is.Zero);
            manager.Undo();
            Assert.That(command.Value, Is.Zero);
            Assert.That(manager.CanRedo, Is.True);
            Assert.That(manager.TryRedo(), Is.True);
            Assert.That(command.Value, Is.EqualTo(1));
            Assert.That(command.Executions, Is.Zero);
            Assert.That(manager.CanRedo, Is.False);
            manager.Undo();
            Assert.That(command.Value, Is.Zero);
            events.Verify(hub => hub.Publish(new CommandStackChangedEvent(command.HintText, true)), Times.Exactly(2));
        }

        [Test]
        public void NoChangeKeepsRedoAndARealNewCommandDiscardsIt()
        {
            var manager = new CommandManager(Mock.Of<IEventHub>(), new ScopedLogger(new ScopeToken()));
            var command = new RedoCommand();
            manager.TryRegisterApplied(command, hasChanges: true);
            manager.Undo();
            Assert.That(manager.TryRegisterApplied(new RedoCommand(), hasChanges: false), Is.False);
            Assert.That(manager.CanUndo(), Is.False);
            Assert.That(manager.CanRedo, Is.True);

            manager.TryRegisterApplied(new RedoCommand(), hasChanges: true);
            Assert.That(manager.TryRedo(), Is.False);
            Assert.That(manager.CanUndo(), Is.True);

            manager.Undo();
            manager.ExecuteCommand(new LegacyCommand());
            Assert.That(manager.TryRedo(), Is.False);
        }

        [Test]
        public void UndoingAnOldCommandStopsReplayAcrossThatBoundary()
        {
            var manager = new CommandManager(Mock.Of<IEventHub>(), new ScopedLogger(new ScopeToken()));
            var legacy = new LegacyCommand();
            manager.ExecuteCommand(legacy);
            manager.TryRegisterApplied(new RedoCommand(), hasChanges: true);
            manager.Undo();
            Assert.That(manager.CanRedo, Is.True);

            manager.Undo();
            Assert.Multiple(() =>
            {
                Assert.That(legacy.Executions, Is.EqualTo(1));
                Assert.That(legacy.Undos, Is.EqualTo(1));
                Assert.That(manager.CanRedo, Is.False);
                Assert.That(manager.TryRedo(), Is.False);
            });
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FailedReplayPreservesBothStacksAndPublishesOnlyFailure(bool undo)
        {
            var events = new Mock<IEventHub>();
            var manager = new CommandManager(events.Object, new ScopedLogger(new ScopeToken()));
            var first = new RedoCommand { Value = 1 };
            var second = new RedoCommand { Value = 1 };
            manager.TryRegisterApplied(first, hasChanges: true);
            manager.TryRegisterApplied(second, hasChanges: true);
            Assert.That(manager.TryUndo(), Is.True);
            events.Invocations.Clear();

            first.FailUndo = undo;
            second.FailRedo = !undo;
            Assert.That(undo ? manager.TryUndo() : manager.TryRedo(), Is.False);
            Assert.That(manager.CanUndo(), Is.True);
            Assert.That(manager.CanRedo, Is.True);
            Assert.That(first.Value, Is.EqualTo(1));
            Assert.That(second.Value, Is.Zero);
            events.Verify(hub => hub.Publish(It.IsAny<CommandStackChangedEvent>()), Times.Never);
            events.Verify(hub => hub.Publish(It.IsAny<CommandStackUndoEvent>()), Times.Never);
            events.Verify(hub => hub.Publish(new CommandReplayFailedEvent(undo ? "Undo" : "Redo", first.HintText, "Replay blocked")),
                Times.Once);

            first.FailUndo = false;
            second.FailRedo = false;
            Assert.That(manager.TryUndo(), Is.True);
            Assert.That(first.Value, Is.Zero);
            Assert.That(manager.TryRedo(), Is.True);
            Assert.That(first.Value, Is.EqualTo(1));
            Assert.That(manager.TryRedo(), Is.True);
            Assert.That(second.Value, Is.EqualTo(1));
        }

        private class LegacyCommand : IAeUndoCommandCommand
        {
            public string HintText => "Change";
            public bool IsMutation => true;
            public int Executions { get; private set; }
            public int Undos { get; private set; }
            public void Execute() => Executions++;
            public virtual void Undo() => Undos++;
        }

        private sealed class RedoCommand : LegacyCommand, IRedoableCommand
        {
            public int Value { get; set; }
            public bool FailUndo { get; set; }
            public bool FailRedo { get; set; }

            public override void Undo()
            {
                if (FailUndo)
                    throw new InvalidOperationException("Replay blocked");
                Value = 0;
            }

            public void Redo()
            {
                if (FailRedo)
                    throw new InvalidOperationException("Replay blocked");
                Value = 1;
            }
        }
    }
}
