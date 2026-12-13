using System.IO;
using System.Text;
using Editors.Shared.Core;
using Editors.Shared.Core.Editors.TextEditor;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.Editors.Shared.Core
{
    public class TextEditorFileTests
    {
        AssetEditorTestRunner _runner = null!;
        IPackFileContainer _pack = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new SharedEditorsPlugin()]);
            _runner.CreateCaContainer();
            _pack = _runner.CreateEmptyPackFile("mod", true);
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        PackFile Add(string name, IDataSource source)
        {
            _runner.PackFileService.AddFilesToPack(_pack, [new NewPackFileEntry("db", new PackFile(name, source))]);
            return _runner.PackFileService.FindFile($@"db\{name}", _pack)!;
        }

        TextEditorViewModel<DefaultTextConverter> Open(PackFile file) =>
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute<TextEditorViewModel<DefaultTextConverter>>(file, SharedEditorsPlugin.TextEditor);

        static IEnumerable<TestCaseData> Encodings()
        {
            yield return new TestCaseData(new UTF8Encoding(false)).SetArgDisplayNames("UTF-8");
            yield return new TestCaseData(new UTF8Encoding(true)).SetArgDisplayNames("UTF-8 with BOM");
            yield return new TestCaseData(new UnicodeEncoding(false, true)).SetArgDisplayNames("UTF-16");
            yield return new TestCaseData(Encoding.Latin1).SetArgDisplayNames("not UTF-8");
        }

        // The editor used to read and write plain ASCII, so a save turned every other character into "?"
        [TestCaseSource(nameof(Encodings))]
        public void Save_KeepsTheFilesCharactersAndEncoding(Encoding encoding)
        {
            byte[] Bytes(string text) => [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
            var file = Add("a.xml", new MemorySource(Bytes("<a>café</a>")));
            var editor = Open(file);
            Assert.That(editor.Text, Is.EqualTo("<a>café</a>"));

            editor.Text = "<a>café é</a>";
            Assert.That(editor.Save(), Is.True);

            Assert.That(file.DataSource.ReadData(), Is.EqualTo(Bytes("<a>café é</a>")));
            Assert.That(editor.Text, Is.EqualTo("<a>café é</a>"));
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Save_WritesCharactersTheOldEncodingDoesNotHave()
        {
            var file = Add("a.xml", new MemorySource(Encoding.Latin1.GetBytes("<a>café</a>")));
            var editor = Open(file);

            editor.Text = "<a>café 震旦</a>";
            Assert.That(editor.Save(), Is.True);

            Assert.That(editor.Text, Is.EqualTo("<a>café 震旦</a>"));
        }

        [Test]
        public void Open_FileThatCannotBeRead_KeepsTheOpenFile()
        {
            var first = Add("a.xml", new MemorySource(Encoding.UTF8.GetBytes("<a/>")));
            var source = new Mock<IDataSource>();
            source.Setup(x => x.ReadData()).Throws(new IOException("the pack is gone"));
            var unreadable = Add("b.xml", source.Object);
            _runner.PackFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>())).Returns(new BrowseDialogResultFile(true, unreadable));
            var editor = Open(first);

            Assert.Throws<IOException>(() => editor.OpenCommand.Execute(null));

            Assert.That(editor.CurrentFile, Is.SameAs(first), "Save must not write a.xml's text to b.xml");
            Assert.That(editor.DisplayName, Is.EqualTo("a.xml"));
            Assert.That(editor.Text, Is.EqualTo("<a/>"));
        }
    }
}
