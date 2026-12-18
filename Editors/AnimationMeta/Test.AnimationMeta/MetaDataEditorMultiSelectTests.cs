using System.Windows;
using System.Windows.Controls;
using Editors.AnimationMeta;
using Editors.AnimationMeta.Presentation;
using Editors.AnimationMeta.Presentation.View;
using Shared.Core.Commands;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.AnimationMeta.Parsing;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.AnimationMeta
{
    [TestFixture]
    public class MetaDataEditorMultiSelectTests
    {
        const string FilePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";

        AssetEditorTestRunner _runner = null!;
        IPackFileContainer _output = null!;
        MetaDataEditorViewModel _editor = null!;

        // Throt.pack's attack_05 meta file open in the Meta editor
        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            _runner.CreateCaContainer();
            _output = _runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true)!;
            _editor = _runner.CommandFactory.Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(_runner.PackFileService.FindFile(FilePath)!, MetaEditorPlugin.MetaEditor);
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [Test]
        public void DeleteAction_MultiSelectedTags_RemovesAllSelectedTags()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);
            var initialCount = _editor.Tags.Count;
            Assert.That(initialCount, Is.GreaterThan(2));

            // Act: Select multiple tags using IsSelected
            var tag1 = _editor.Tags[0];
            var tag2 = _editor.Tags[1];
            tag1.IsSelected = true;
            tag2.IsSelected = true;

            _editor.Delete();

            // Assert: Both selected tags should be removed
            Assert.That(_editor.Tags.Count, Is.EqualTo(initialCount - 2));
            Assert.That(_editor.Tags, Does.Not.Contain(tag1));
            Assert.That(_editor.Tags, Does.Not.Contain(tag2));

            // Verify persistence
            _editor.Save();
            var savedFile = _runner.PackFileService.FindFile(FilePath, _output);
            Assert.That(savedFile, Is.Not.Null);

            var parser = _runner.GetRequiredServiceInCurrentEditorScope<MetaDataFileParser>();
            var parsedFile = parser.ParseFile(savedFile);
            Assert.That(parsedFile.Attributes.Count, Is.EqualTo(initialCount - 2));
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void Entries_out_of_view_are_selected_too()
        {
            var entry = _editor.ParsedFile!.Attributes[4];
            _editor.ParsedFile.Attributes.AddRange(Enumerable.Repeat(entry, 100));
            _editor.UpdateView();
            var view = new MetaDataEntryView { DataContext = _editor };
            view.Measure(new Size(300, 250));
            view.Arrange(new Rect(0, 0, 300, 250));
            view.UpdateLayout();
            var list = ((DockPanel)view.Content).Children.OfType<ListView>().Single();

            list.SelectedItem = _editor.Tags.Last();
            Assert.That(_editor.Tags.Where(x => x.IsSelected), Is.EqualTo(new[] { _editor.Tags.Last() }));

            list.SelectAll();
            Assert.That(_editor.Tags.All(x => x.IsSelected), Is.True);
        }

        [Test]
        public void DeleteAction_SingleSelectedTag_RemovesTag()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);
            var initialCount = _editor.Tags.Count;

            // Act: Select a single tag using IsSelected
            var tagToDelete = _editor.Tags.Last();
            tagToDelete.IsSelected = true;

            _editor.Delete();

            // Assert
            Assert.That(_editor.Tags.Count, Is.EqualTo(initialCount - 1));
            Assert.That(_editor.Tags, Does.Not.Contain(tagToDelete));
        }

        [Test]
        public void DeleteAction_NoSelection_DoesNothing()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);
            var initialCount = _editor.Tags.Count;

            // Clear all selection states
            foreach (var tag in _editor.Tags)
                tag.IsSelected = false;

            // Act
            _editor.Delete();

            // Assert: No tags should be deleted
            Assert.That(_editor.Tags.Count, Is.EqualTo(initialCount));
        }

        [Test]
        public void MoveUpAction_MultiSelectedTags_MovesAllSelectedAsBlock()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);
            Assert.That(_editor.Tags.Count, Is.GreaterThan(3));

            // Select consecutive tags to test block movement
            var tag1 = _editor.Tags[2];
            var tag2 = _editor.Tags[3];
            tag1.IsSelected = true;
            tag2.IsSelected = true;

            // The tags themselves, not their types: two neighbours of the same type would pass a type check unmoved
            var input1 = tag1._input;
            var input2 = tag2._input;

            // Act
            _editor.MoveUpActionCommand.Execute(null);

            // Assert: Both tags should move up together, maintaining their order
            Assert.That(_editor.Tags[1]._input, Is.SameAs(input1));
            Assert.That(_editor.Tags[2]._input, Is.SameAs(input2));
            Assert.That(_editor.Tags[1].IsSelected, Is.True);
            Assert.That(_editor.Tags[2].IsSelected, Is.True);
        }

        [Test]
        public void MoveDownAction_MultiSelectedTags_MovesAllSelectedAsBlock()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);
            Assert.That(_editor.Tags.Count, Is.GreaterThan(3));

            // Select consecutive tags to test block movement
            var tag1 = _editor.Tags[1];
            var tag2 = _editor.Tags[2];
            tag1.IsSelected = true;
            tag2.IsSelected = true;

            var input1 = tag1._input;
            var input2 = tag2._input;

            // Act
            _editor.MoveDownActionCommand.Execute(null);

            // Assert: Both tags should move down together, maintaining their order
            Assert.That(_editor.Tags[2]._input, Is.SameAs(input1));
            Assert.That(_editor.Tags[3]._input, Is.SameAs(input2));
            Assert.That(_editor.Tags[2].IsSelected, Is.True);
            Assert.That(_editor.Tags[3].IsSelected, Is.True);
        }

        [Test]
        public void MoveUpAction_SingleSelectedTag_MovesTag()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);

            // Act: Select a single tag using IsSelected
            _editor.Tags[4].IsSelected = true;
            var input = _editor.Tags[4]._input;

            _editor.MoveUpActionCommand.Execute(null);

            // Assert: Tag should move up one position
            Assert.That(_editor.Tags[3]._input, Is.SameAs(input));

            // Verify persistence
            _editor.Save();
            var savedFile = _runner.PackFileService.FindFile(FilePath, _output);
            var parser = _runner.GetRequiredServiceInCurrentEditorScope<MetaDataFileParser>();
            var parsedFile = parser.ParseFile(savedFile);
            Assert.That(parsedFile.Attributes[3], Is.InstanceOf(input.GetType()), "a re-read file has new objects, so only the type can be compared");
        }

        [Test]
        public void MoveUpAction_TopTag_DoesNothing()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);

            // Act
            _editor.Tags[0].IsSelected = true;
            var input = _editor.Tags[0]._input;

            _editor.MoveUpActionCommand.Execute(null);

            // Assert: Tag should remain at position 0
            Assert.That(_editor.Tags[0]._input, Is.SameAs(input));
        }

        [Test]
        public void MoveDownAction_BottomTag_DoesNothing()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);

            // Act
            _editor.Tags[^1].IsSelected = true;
            var input = _editor.Tags[^1]._input;

            _editor.MoveDownActionCommand.Execute(null);

            // Assert: Tag should remain at the last position
            Assert.That(_editor.Tags[^1]._input, Is.SameAs(input));
        }

        [Test]
        public void MoveDownAction_NoSelection_DoesNothing()
        {
            Assert.That(_editor.ParsedFile, Is.Not.Null);

            var initial = _editor.Tags.Select(t => t._input).ToList();
            Assert.That(initial, Has.Count.GreaterThan(1), "there is something that could move");

            // Clear all selection states
            foreach (var tag in _editor.Tags)
                tag.IsSelected = false;

            // Act
            _editor.MoveDownActionCommand.Execute(null);

            // Assert: the same tag objects, in the same order
            var current = _editor.Tags.Select(t => t._input).ToList();
            Assert.That(current, Has.Count.EqualTo(initial.Count));
            for (var i = 0; i < initial.Count; i++)
                Assert.That(current[i], Is.SameAs(initial[i]), $"tag {i}");
        }
    }
}
