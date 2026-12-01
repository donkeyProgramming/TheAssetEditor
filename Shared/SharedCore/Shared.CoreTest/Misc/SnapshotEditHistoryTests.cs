using Shared.Core.Misc;

namespace Shared.CoreTest.Misc
{
    // The step logic itself is covered by CscEditHistoryTests (Test.CscEditor), which runs on this class
    public class SnapshotEditHistoryTests
    {
        sealed class Document
        {
            public byte[] Bytes = [0];
            public int Changed;
            public SnapshotEditHistory<int> History { get; }

            public Document(int maxSteps = SnapshotEditHistory<int>.DefaultMaxSteps, long maxBytes = SnapshotEditHistory<int>.DefaultMaxBytes)
            {
                History = new SnapshotEditHistory<int>(() => (byte[])Bytes.Clone(), () => 0, (bytes, _) => Bytes = bytes, maxSteps, maxBytes);
                History.Changed += () => Changed++;
                History.InitializeFromCurrent();
            }

            public void Edit(byte value, int size = 1)
            {
                Bytes = Enumerable.Repeat(value, size).ToArray();
                History.RecordChange();
            }

            public int UndoAll()
            {
                var count = 0;
                while (History.Undo())
                    count++;
                return count;
            }
        }

        [Test]
        public void An_unrecorded_change_is_undone_on_its_own_first()
        {
            var doc = new Document();
            doc.Edit(1);
            doc.Bytes = [2];
            doc.History.MarkUnrecordedChange();

            Assert.That(doc.History.Undo(), Is.True);
            Assert.That(doc.Bytes[0], Is.EqualTo(1));
            Assert.That(doc.History.HasUnsavedChanges, Is.True);

            Assert.That(doc.History.Undo(), Is.True);
            Assert.That(doc.Bytes[0], Is.EqualTo(0));
            Assert.That(doc.History.HasUnsavedChanges, Is.False);

            Assert.That(doc.History.Redo(), Is.True);
            Assert.That(doc.Bytes[0], Is.EqualTo(1));
        }

        [Test]
        public void A_new_document_stays_unsaved_with_nothing_to_undo()
        {
            var doc = new Document();
            doc.History.MarkUnsaved();
            Assert.That(doc.History.CanUndo, Is.False);
            Assert.That(doc.History.HasUnsavedChanges, Is.True);

            doc.Edit(1);
            doc.UndoAll();
            Assert.That(doc.History.HasUnsavedChanges, Is.True);

            doc.History.MarkSaved();
            Assert.That(doc.History.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Old_steps_are_dropped_once_the_byte_budget_is_used()
        {
            var doc = new Document(maxBytes: 3000);
            for (byte i = 1; i <= 10; i++)
                doc.Edit(i, size: 1000);

            Assert.That(doc.UndoAll(), Is.EqualTo(3));
            Assert.That(doc.Bytes[0], Is.EqualTo(7));
        }

        [Test]
        public void A_document_bigger_than_the_budget_still_keeps_its_last_step()
        {
            var doc = new Document(maxBytes: 10);
            doc.Edit(1, size: 100);
            doc.Edit(2, size: 100);

            Assert.That(doc.UndoAll(), Is.EqualTo(1));
            Assert.That(doc.Bytes[0], Is.EqualTo(1));
        }

        [Test]
        public void Old_steps_are_dropped_past_the_step_limit()
        {
            var doc = new Document(maxSteps: 2);
            doc.Edit(1);
            doc.Edit(2);
            doc.Edit(3);

            Assert.That(doc.UndoAll(), Is.EqualTo(2));
            Assert.That(doc.Bytes[0], Is.EqualTo(1));
        }

        [Test]
        public void Clear_leaves_nothing_to_undo_and_ignores_changes()
        {
            var doc = new Document();
            doc.Edit(1);
            doc.History.Clear();
            doc.Edit(2);

            Assert.That(doc.History.HasDocument, Is.False);
            Assert.That(doc.History.CanUndo, Is.False);
            Assert.That(doc.History.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Changed_fires_on_record_undo_redo_and_save()
        {
            var doc = new Document();
            var start = doc.Changed;
            doc.Edit(1);
            doc.History.Undo();
            doc.History.Redo();
            doc.History.MarkSaved();
            Assert.That(doc.Changed - start, Is.EqualTo(4));
        }
    }
}
