using Editors.CscEditor.Data;
using Editors.CscEditor.Services;
using Moq;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;

namespace Test.CscEditor
{
    public class CscDocumentTests
    {
        Mock<IFileSaveService> _fileSaveService = null!;
        CscSelectionSnapshot _selection;
        CscDocument _document = null!;

        [SetUp]
        public void Setup()
        {
            _fileSaveService = new Mock<IFileSaveService>();
            _selection = CscSelectionSnapshot.None;
            _document = new CscDocument(_fileSaveService.Object, () => _selection);
        }

        static PackFile SceneFile(string name) => PackFile.CreateFromBytes(name, CscSceneRoundTripTests.BuildSceneWithManifestBytes(elementCount: 2));

        [Test]
        public void A_file_that_does_not_parse_leaves_the_open_one_and_where_it_saves()
        {
            var open = SceneFile("open.csc");
            _document.Load(open);
            var data = _document.Data;

            Assert.That(() => _document.Load(PackFile.CreateFromBytes("broken.csc", [1, 2, 3])), Throws.Exception);

            Assert.That(_document.File, Is.SameAs(open));
            Assert.That(_document.Name, Is.EqualTo("open.csc"));
            Assert.That(_document.Data, Is.SameAs(data));
        }

        [Test]
        public void New_is_unsaved_with_nothing_to_undo_and_stays_unsaved_when_the_save_is_cancelled()
        {
            _document.New();
            Assert.That(_document.File, Is.Null);
            Assert.That(_document.Name, Is.EqualTo(CscDocument.NewFileName));
            Assert.That(_document.HasUnsavedChanges, Is.True);
            Assert.That(_document.CanUndo, Is.False);

            Assert.That(_document.Save(), Is.Null);
            Assert.That(_document.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Undo_puts_back_the_scene_and_hands_back_the_selection_from_before_the_edit()
        {
            _document.Load(SceneFile("open.csc"));
            CscSelectionSnapshot? replacedWith = null;
            _document.Replaced += selection => replacedWith = selection;

            _selection = CscSelectionSnapshot.Element(_document.Data!.Elements[0].Id);
            var before = _selection;
            _document.Data.Duration += 3;
            _document.RecordChange();

            Assert.That(_document.Undo(), Is.True);
            Assert.That(_document.Data!.Duration, Is.EqualTo(20f));
            Assert.That(replacedWith, Is.EqualTo(before));
            Assert.That(_document.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Edits_recorded_while_undo_rebuilds_the_view_are_not_steps()
        {
            _document.Load(SceneFile("open.csc"));
            _document.Data!.Duration += 3;
            _document.RecordChange();

            // The view catching up with the replaced scene records an edit
            _document.Replaced += _ =>
            {
                _document.Data!.Duration += 1;
                _document.RecordChange();
            };
            _document.Undo();

            Assert.That(_document.CanRedo, Is.True, "a step recorded during undo would have dropped the redo");
        }

        [Test]
        public void A_structural_edit_of_several_parts_is_one_step()
        {
            _document.Load(SceneFile("open.csc"));
            _document.RunAsOneStep(() =>
            {
                _document.Data!.Duration += 1;
                _document.RecordChange();
                _document.Data!.RemoveElementSubtree(_document.Data.Elements[0]);
                _document.RecordChange();
            });

            Assert.That(_document.Undo(), Is.True);
            Assert.That(_document.Data!.Elements, Has.Count.EqualTo(2));
            Assert.That(_document.Data.Duration, Is.EqualTo(20f));
            Assert.That(_document.CanUndo, Is.False);
        }

        [Test]
        public void Save_takes_the_saved_file_as_its_file()
        {
            var open = SceneFile("open.csc");
            _document.Load(open);
            _document.Data!.Duration += 3;
            _document.RecordChange();
            var saved = PackFile.CreateFromBytes("open.csc", []);
            _fileSaveService.Setup(x => x.SaveOpenFile(open, ".csc", It.IsAny<byte[]>())).Returns(saved);

            Assert.That(_document.Save(), Is.SameAs(saved));
            Assert.That(_document.File, Is.SameAs(saved));
            Assert.That(_document.HasUnsavedChanges, Is.False);
        }
    }
}
