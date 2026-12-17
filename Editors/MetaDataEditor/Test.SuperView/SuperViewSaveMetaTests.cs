using Editors.SuperView;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Test.TestingUtility.Shared;

namespace Test.SuperView
{
    public class SuperViewSaveMetaTests
    {
        AssetEditorTestRunner _runner = null!;
        SuperViewViewModel _superView = null!;
        IPackFileContainer _output = null!;

        [SetUp]
        public void Setup() => (_runner, _output, _superView) = ThrotSuperView.Open();

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        // A pack loaded after the editable one has its own copy of the META, which wins a plain look-up of the path
        [Test]
        public void Saving_a_meta_keeps_the_saved_file_when_another_pack_overrides_its_path()
        {
            var editor = _superView.MetaEditor;
            var loaded = editor.CurrentFile!;
            var metaPath = _runner.PackFileService.GetFullPath(loaded);
            var other = _runner.CreateEmptyPackFile("other", false);
            _runner.PackFileService.AddFilesToPack(other, [new NewPackFileEntry(System.IO.Path.GetDirectoryName(metaPath)!, PackFile.CreateFromBytes(loaded.Name, loaded.DataSource.ReadData()))]);
            Assert.That(_runner.PackFileService.FindFile(metaPath), Is.SameAs(other.FindFile(metaPath)));

            editor.Tags.Last().IsSelected = true;
            editor.DeleteActionCommand.Execute(null);
            Assert.That(editor.Save(), Is.True);

            var saved = _runner.PackFileService.FindFile(metaPath, _output);
            Assert.That(saved, Is.Not.Null);
            Assert.That(_superView.SceneObjects[0].Data.MetaData, Is.SameAs(saved));
            Assert.That(editor.CurrentFile, Is.SameAs(saved));
        }
    }
}
