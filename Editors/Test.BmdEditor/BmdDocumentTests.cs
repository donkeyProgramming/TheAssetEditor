using Editors.BmdEditor.Services;
using Moq;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.Bmd;

namespace Test.BmdEditor
{
    public class BmdDocumentTests
    {
        Mock<IFileSaveService> _fileSaveService = null!;
        int _selection;
        BmdDocument _document = null!;

        [SetUp]
        public void Setup()
        {
            _fileSaveService = new Mock<IFileSaveService>();
            _selection = -1;
            _document = new BmdDocument(_fileSaveService.Object, () => _selection);
        }

        static PackFile PrefabFile(string name, Action<BmdFile>? edit = null)
        {
            var bmd = BmdElementFactory.CreateEmptyPrefab();
            edit?.Invoke(bmd);
            return PackFile.CreateFromBytes(name, BmdWriter.Write(bmd));
        }

        [Test]
        public void A_file_that_does_not_parse_leaves_the_open_one_and_where_it_saves()
        {
            var open = PrefabFile("open.bmd");
            _document.Load(open);
            var data = _document.Data;

            Assert.That(() => _document.Load(PackFile.CreateFromBytes("broken.bmd", [1, 2, 3])), Throws.Exception);

            Assert.That(_document.File, Is.SameAs(open));
            Assert.That(_document.Name, Is.EqualTo("open.bmd"));
            Assert.That(_document.Data, Is.SameAs(data));
        }

        [Test]
        public void New_is_unsaved_with_nothing_to_undo_and_stays_unsaved_when_the_save_is_cancelled()
        {
            _document.New();
            Assert.That(_document.File, Is.Null);
            Assert.That(_document.Name, Is.EqualTo(BmdDocument.NewFileName));
            Assert.That(_document.HasUnsavedChanges, Is.True);
            Assert.That(_document.CanUndo, Is.False);

            Assert.That(_document.Save(), Is.Null);
            Assert.That(_document.HasUnsavedChanges, Is.True);
            _fileSaveService.Verify(x => x.SaveOpenFile(null, BmdFileNames.BmdExtension, It.IsAny<byte[]>()));
        }

        [Test]
        public void Undo_puts_back_the_data_and_hands_back_the_selection_from_before_the_edit()
        {
            _document.Load(PrefabFile("open.bmd"));
            int? replacedWith = null;
            _document.Replaced += selection => replacedWith = selection;

            _selection = 3;
            _document.Data!.PointLights.Add(BmdElementFactory.CreatePointLight());
            _document.RecordChange();
            Assert.That(_document.HasUnsavedChanges, Is.True);

            Assert.That(_document.Undo(), Is.True);
            Assert.That(_document.Data!.PointLights, Is.Empty);
            Assert.That(replacedWith, Is.EqualTo(3));
            Assert.That(_document.HasUnsavedChanges, Is.False);

            Assert.That(_document.Redo(), Is.True);
            Assert.That(_document.Data!.PointLights, Has.Count.EqualTo(1));
        }

        [Test]
        public void Save_writes_the_same_kind_of_file_and_takes_the_saved_one_as_its_file()
        {
            var open = PrefabFile("battle.bin");
            _document.Load(open);
            _document.Data!.PointLights.Add(BmdElementFactory.CreatePointLight());
            _document.RecordChange();

            var saved = PackFile.CreateFromBytes("battle.bin", []);
            byte[]? written = null;
            _fileSaveService.Setup(x => x.SaveOpenFile(open, ".bin", It.IsAny<byte[]>()))
                .Callback<PackFile?, string, byte[]>((_, _, bytes) => written = bytes)
                .Returns(saved);

            Assert.That(_document.Save(), Is.SameAs(saved));
            Assert.That(_document.File, Is.SameAs(saved));
            Assert.That(_document.HasUnsavedChanges, Is.False);
            using var stream = new MemoryStream(written!);
            Assert.That(new BmdParser(stream).Parse().PointLights, Has.Count.EqualTo(1));
        }

        [Test]
        public void HistoryChanged_fires_on_load_edit_and_undo()
        {
            var count = 0;
            _document.HistoryChanged += () => count++;
            _document.Load(PrefabFile("open.bmd"));
            _document.Data!.PointLights.Add(BmdElementFactory.CreatePointLight());
            _document.RecordChange();
            _document.Undo();
            Assert.That(count, Is.EqualTo(3));
        }
    }
}
