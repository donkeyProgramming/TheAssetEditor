using System.IO;
using System.Text;
using Editors.Shared.Core;
using Editors.Shared.Core.Editors.TextEditor;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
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
        public void LoadFile_ThatCannotBeRead_KeepsTheOpenFile()
        {
            var first = Add("a.xml", new MemorySource(Encoding.UTF8.GetBytes("<a/>")));
            var source = new Mock<IDataSource>();
            source.Setup(x => x.ReadData()).Throws(new IOException("the pack is gone"));
            var unreadable = Add("b.xml", source.Object);
            var editor = Open(first);

            Assert.Throws<IOException>(() => editor.LoadFile(unreadable));

            Assert.That(editor.CurrentFile, Is.SameAs(first), "Save must not write a.xml's text to b.xml");
            Assert.That(editor.DisplayName, Is.EqualTo("a.xml"));
            Assert.That(editor.Text, Is.EqualTo("<a/>"));
        }

        // A tab opened from the Editors menu has no file to save typing to
        [Test]
        public void TextEditor_CanOnlyBeEditedCopiedAndSavedAs_OnceAFileIsOpen()
        {
            var editor = (TextEditorViewModel<DefaultTextConverter>)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(SharedEditorsPlugin.TextEditor);
            var isReadOnly = false;
            var textBox = new Mock<ITextEditor>();
            textBox.Setup(x => x.SetReadOnly(It.IsAny<bool>())).Callback((bool value) => isReadOnly = value);

            editor.SetEditor(textBox.Object);
            Assert.That((isReadOnly, editor.CanSaveAs, editor.CanCopy, editor.CanPaste), Is.EqualTo((true, false, false, false)));

            editor.LoadFile(Add("a.xml", new MemorySource(Encoding.UTF8.GetBytes("<a/>"))));
            Assert.That((isReadOnly, editor.CanSaveAs, editor.CanCopy, editor.CanPaste), Is.EqualTo((false, true, true, true)));

            editor.Copy();
            textBox.Verify(x => x.Copy(), Times.Once);
            editor.Paste();
            textBox.Verify(x => x.Paste(), Times.Once);
        }

        [Test]
        public void TextViewer_CanBeCopiedFromButNotPastedInto()
        {
            var viewer = new TextViewerViewModel<DefaultTextConverter>(new DefaultTextConverter());
            var textBox = new Mock<ITextEditor>();
            viewer.SetEditor(textBox.Object);
            Assert.That((viewer.CanCopy, viewer.CanPaste), Is.EqualTo((false, false)), "no file");

            viewer.LoadFile(Add("a.xml", new MemorySource(Encoding.UTF8.GetBytes("<a/>"))));

            Assert.That((viewer.CanCopy, viewer.CanPaste), Is.EqualTo((true, false)));
            textBox.Verify(x => x.SetReadOnly(false), Times.Never);
        }

        [TestCase("a.xml", @"db\copy", @"db\copy.xml")]
        [TestCase("a.xml.material", @"db\copy", @"db\copy.xml.material")]
        public void SaveAs_KeepsTheFileTypeAndFollowsTheNewFile(string name, string typedPath, string savedPath)
        {
            var file = Add(name, new MemorySource(Encoding.UTF8.GetBytes("<a/>")));
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, typedPath));
            var editor = Open(file);
            editor.Text = "<b/>";

            Assert.That(editor.SaveAs(), Is.True);

            var copy = _runner.PackFileService.FindFile(savedPath, _pack);
            Assert.That(copy, Is.Not.Null);
            Assert.That(Encoding.UTF8.GetString(copy!.DataSource.ReadData()), Is.EqualTo("<b/>"));
            Assert.That(editor.CurrentFile, Is.SameAs(copy));
            Assert.That(editor.DisplayName, Is.EqualTo(copy.Name));
            Assert.That(editor.HasUnsavedChanges, Is.False);
            Assert.That(Encoding.UTF8.GetString(file.DataSource.ReadData()), Is.EqualTo("<a/>"));
        }
    }
}
