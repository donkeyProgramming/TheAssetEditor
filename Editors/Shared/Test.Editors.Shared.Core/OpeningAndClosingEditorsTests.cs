using System.Text;
using AssetEditor.Services;
using Editors.Shared.Core;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace Test.Editors.Shared.Core
{
    // How EditorManager creates, reuses and tears down editors and their DI scopes
    public class OpeningAndClosingEditorsTests
    {
        AssetEditorTestRunner _runner = null!;
        EditorManager _editors = null!;
        IScopeRepository _scopes = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [SetUp]
        public void Setup()
        {
            ProbeEditor.Log.Clear();
            _runner = new AssetEditorTestRunner([new SharedEditorsPlugin(), new ProbeEditorPlugin()]);
            _runner.CreateCaContainer(); // packs are refused, with a message box, until game packs are loaded
            _editors = (EditorManager)_runner.ServiceProvider.GetRequiredService<IEditorManager>();
            _scopes = _runner.ServiceProvider.GetRequiredService<IScopeRepository>();

            var container = _runner.CreateEmptyPackFile("mod", false);
            _runner.PackFileService.AddFilesToPack(container, [
                new NewPackFileEntry("db", new PackFile("a.xml", Source("<a/>"))),
                new NewPackFileEntry("db", new PackFile("good.probe", Source("fine"))),
                new NewPackFileEntry("db", new PackFile("broken.probe", Source(ProbeEditor.Broken)))]);
        }

        static MemorySource Source(string text) => new(Encoding.UTF8.GetBytes(text));
        PackFile File(string path) => _runner.PackFileService.FindFile(path)!;

        [Test]
        public void OpeningAnOpenFile_SelectsItsTab_WithoutCreatingAnotherEditor()
        {
            var first = _editors.CreateFromFile(File(@"db\good.probe"), null);
            var scopesBefore = _scopes.GetEditorHandles().Count;

            var second = _editors.CreateFromFile(File(@"db\good.probe"), null);

            Assert.That(second, Is.SameAs(first));
            Assert.That(_scopes.GetEditorHandles(), Has.Count.EqualTo(scopesBefore));
            Assert.That(ProbeEditor.Log.Count(x => x == "created"), Is.EqualTo(1));
        }

        [Test]
        public void OpeningAnOpenFile_InAnotherEditor_OpensASecondTab()
        {
            var text = _editors.CreateFromFile(File(@"db\a.xml"), SharedEditorsPlugin.TextEditor);

            var probe = _editors.CreateFromFile(File(@"db\a.xml"), ProbeEditorPlugin.Id);

            Assert.That(probe, Is.InstanceOf<ProbeEditor>());
            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { text, probe }));
            Assert.That(_editors.SelectedEditorIndex, Is.EqualTo(1));
        }

        [Test]
        public void OpeningAnOpenFile_InTheEditorItIsOpenIn_SelectsThatTab()
        {
            var text = _editors.CreateFromFile(File(@"db\a.xml"), SharedEditorsPlugin.TextEditor);
            _editors.CreateFromFile(File(@"db\a.xml"), ProbeEditorPlugin.Id);

            var again = _editors.CreateFromFile(File(@"db\a.xml"), SharedEditorsPlugin.TextEditor);

            Assert.That(again, Is.SameAs(text));
            Assert.That(_editors.CurrentEditorsList, Has.Count.EqualTo(2));
            Assert.That(_editors.SelectedEditorIndex, Is.EqualTo(0));
        }
    }

    // An editor for .probe files (and .xml when asked for by id) that records its lifecycle
    public class ProbeEditor : IEditorInterface, IFileEditor, IDisposable
    {
        public const string Broken = "broken";
        public static readonly List<string> Log = [];

        public ProbeEditor() => Log.Add("created");

        public string DisplayName { get; set; } = "Probe";
        public PackFile CurrentFile { get; private set; } = null!;

        public void LoadFile(PackFile file)
        {
            if (Encoding.UTF8.GetString(file.DataSource.ReadData()) == Broken)
                throw new System.IO.InvalidDataException($"{file.Name} is broken");
            CurrentFile = file;
            DisplayName = file.Name;
        }

        public bool IsDisposed { get; private set; }
        public void Close() => Log.Add(IsDisposed ? "close after dispose" : "close");
        public void Dispose()
        {
            Log.Add("dispose");
            IsDisposed = true;
        }
    }

    public class ProbeEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId Id = new("Probe_Editor");
        public override PluginInfo Info => new("probe-editor", "Probe editor");

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<ProbeEditor, object>(Id, "Probe")
                .AddExtension(".probe", EditorPriority.Default)
                .AddExtension(".xml", EditorPriority.Low);
        }
    }
}
