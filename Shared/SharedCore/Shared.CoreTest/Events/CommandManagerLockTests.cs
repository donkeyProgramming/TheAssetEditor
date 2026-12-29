using Moq;
using Shared.Core.Events;
using Shared.Core.Services;
using Test.TestingUtility.TestUtility;

namespace Shared.CoreTest.Events
{
    public class CommandManagerLockTests
    {
        private static CommandManager Create() => new(Mock.Of<IEventHub>(), MockScopedLogger.Create(), Mock.Of<IStandardDialogs>());

        [Test]
        public void RefusedCommandsAreDroppedAndAllowedOnesRun()
        {
            var manager = Create();
            using var _ = manager.TryLock(c => c is AllowedCommand);

            var refused = new RefusedCommand();
            var allowed = new AllowedCommand();
            manager.ExecuteCommand(refused);
            manager.ExecuteCommand(allowed);

            Assert.That(refused.Executions, Is.Zero);
            Assert.That(allowed.Executions, Is.EqualTo(1));
            Assert.That(manager.CanUndo(), Is.True);
        }

        [Test]
        public void SecondLockIsRefusedUntilTheFirstIsReleased()
        {
            var manager = Create();
            var first = manager.TryLock(_ => true);
            Assert.That(first, Is.Not.Null);
            Assert.That(manager.TryLock(_ => true), Is.Null);
            first!.Dispose();
            Assert.That(manager.TryLock(_ => true), Is.Not.Null);
        }

        [Test]
        public void UndoStopsAtTheFloor()
        {
            var manager = Create();
            var before = new AllowedCommand();
            manager.ExecuteCommand(before);

            using (manager.TryLock(_ => true))
            {
                var during = new AllowedCommand();
                manager.ExecuteCommand(during);

                Assert.That(manager.TryUndo(), Is.True);
                Assert.That(during.Undos, Is.EqualTo(1));
                Assert.That(manager.CanUndo(), Is.False);
                Assert.That(manager.TryUndo(), Is.False);
                Assert.That(before.Undos, Is.Zero);
            }

            Assert.That(manager.CanUndo(), Is.True);
        }

        [Test]
        public void RedoFromBeforeTheLockIsHiddenAndRestoredWhenHistoryIsBackAtTheFloor()
        {
            var manager = Create();
            var old = new AllowedCommand { Value = 1 };
            manager.TryRegisterApplied(old, hasChanges: true);
            manager.Undo();
            Assert.That(manager.CanRedo, Is.True);

            using (manager.TryLock(_ => true))
            {
                Assert.That(manager.CanRedo, Is.False);
                manager.ExecuteCommand(new AllowedCommand());
                manager.Undo();
            }

            Assert.That(manager.TryRedo(), Is.True);
            Assert.That(old.Value, Is.EqualTo(1));
        }

        [Test]
        public void RedoFromBeforeTheLockIsDroppedWhenSomethingWasKept()
        {
            var manager = Create();
            var old = new AllowedCommand { Value = 1 };
            manager.TryRegisterApplied(old, hasChanges: true);
            manager.Undo();

            using (manager.TryLock(_ => true))
                manager.ExecuteCommand(new AllowedCommand());

            Assert.That(manager.CanRedo, Is.False);
            Assert.That(manager.CanUndo(), Is.True);
        }

        [Test]
        public void RedoRecordedDuringTheLockComesBackOnTopOfTheOldOnes()
        {
            var manager = Create();
            var old = new AllowedCommand { Value = 1 };
            manager.TryRegisterApplied(old, hasChanges: true);
            manager.Undo();
            var during = new AllowedCommand { Value = 1 };

            using (manager.TryLock(_ => true))
            {
                manager.TryRegisterApplied(during, hasChanges: true);
                manager.Undo();
            }

            Assert.That(manager.TryRedo(), Is.True);
            Assert.That(during.Value, Is.EqualTo(1));
            Assert.That(manager.TryRedo(), Is.True);
            Assert.That(old.Value, Is.EqualTo(1));
        }

        [Test]
        public void RedoFromBeforeTheLockSurvivesCommandsThatDoNotChangeTheDocument()
        {
            var manager = Create();
            var old = new AllowedCommand { Value = 1 };
            manager.TryRegisterApplied(old, hasChanges: true);
            manager.Undo();
            var selection = new SelectionOnlyCommand();

            using (manager.TryLock(_ => true))
            {
                manager.ExecuteCommand(selection);
                manager.ExecuteCommand(new SelectionOnlyCommand());
                Assert.That(manager.CanRedo, Is.False, "hidden while locked");
            }

            Assert.That(manager.CanRedo, Is.True);
            Assert.That(manager.CanUndo(), Is.True, "the selection stays in the history");
            Assert.That(manager.TryRedo(), Is.True);
            Assert.That(old.Value, Is.EqualTo(1));
        }

        [Test]
        public void RedoFromBeforeTheLockIsDroppedWhenAMutationFollowedASelection()
        {
            var manager = Create();
            manager.TryRegisterApplied(new AllowedCommand(), hasChanges: true);
            manager.Undo();

            using (manager.TryLock(_ => true))
            {
                manager.ExecuteCommand(new SelectionOnlyCommand());
                manager.ExecuteCommand(new AllowedCommand());
            }

            Assert.That(manager.CanRedo, Is.False);
        }

        [Test]
        public void RedoFromBeforeTheLockSurvivesASelectionThatWasUndoneDuringTheLock()
        {
            var manager = Create();
            var old = new AllowedCommand();
            manager.TryRegisterApplied(old, hasChanges: true);
            manager.Undo();
            var selection = new SelectionOnlyCommand();

            using (manager.TryLock(_ => true))
            {
                manager.ExecuteCommand(selection);
                manager.Undo();
            }

            Assert.That(selection.Undos, Is.EqualTo(1));
            Assert.That(manager.TryRedo(), Is.True);
            Assert.That(old.Value, Is.EqualTo(1));
        }

        [Test]
        public void DisposingTwiceIsHarmless()
        {
            var manager = Create();
            var handle = manager.TryLock(_ => false)!;
            handle.Dispose();
            var second = manager.TryLock(_ => true);
            handle.Dispose();
            Assert.That(manager.TryLock(_ => true), Is.Null);
            second!.Dispose();
        }

        private sealed class SelectionOnlyCommand : IAeUndoCommandCommand
        {
            public string HintText => "Select";
            public bool IsMutation => false;
            public int Undos { get; private set; }
            public void Execute() { }
            public void Undo() => Undos++;
        }

        private class RefusedCommand : IAeUndoCommandCommand
        {
            public string HintText => "Refused";
            public bool IsMutation => true;
            public int Executions { get; private set; }
            public int Undos { get; private set; }
            public void Execute() => Executions++;
            public void Undo() => Undos++;
        }

        private sealed class AllowedCommand : RefusedCommand, IRedoableCommand
        {
            public int Value { get; set; }
            public void Redo() => Value = 1;
        }
    }
}
