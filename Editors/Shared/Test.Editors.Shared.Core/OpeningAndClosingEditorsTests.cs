using System.Text;
using AssetEditor.Hosting;
using Editors.Shared.Core;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.Editors.Shared.Core
{
    // How EditorManager creates, reuses and tears down editors and their DI scopes
    public class OpeningAndClosingEditorsTests
    {
        AssetEditorTestRunner _runner = null!;
        EditorManager _editors = null!;
        IScopeRepository _scopes = null!;
        IPackFileContainer _mod = null!;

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

            _mod = _runner.CreateEmptyPackFile("mod", false);
            _runner.PackFileService.AddFilesToPack(_mod, [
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
        public void OpeningAFile_UsesTheSelectedTab_WhenItIsEmpty()
        {
            var empty = _editors.Create(ProbeEditorPlugin.Id);

            var opened = _editors.CreateFromFile(File(@"db\good.probe"), null);

            Assert.That(opened, Is.SameAs(empty));
            Assert.That(((ProbeEditor)empty).CurrentFile, Is.SameAs(File(@"db\good.probe")));
            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { empty }));
            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created" }));

            // The tab has to know the file's pack now, to close with it
            _runner.PackFileService.DeleteFile(_mod, File(@"db\good.probe"));
            Assert.That(_editors.CurrentEditorsList, Is.Empty);
        }

        [Test]
        public void OpeningAFile_OpensANewTab_WhenTheSelectedTabHasUnsavedChangesOrIsAnotherKindOfEditor()
        {
            var changed = (ProbeEditor)_editors.Create(ProbeEditorPlugin.Id);
            changed.HasUnsavedChanges = true;
            var probe = _editors.CreateFromFile(File(@"db\good.probe"), null);
            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { changed, probe }));

            var empty = _editors.Create(ProbeEditorPlugin.Id);
            var text = _editors.CreateFromFile(File(@"db\a.xml"), SharedEditorsPlugin.TextEditor);
            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { changed, probe, empty, text }));
            Assert.That(((ProbeEditor)empty).IsEmpty, Is.True);
        }

        [Test]
        public void OpeningAFileThatFailsToLoad_KeepsTheEmptyTab()
        {
            var empty = _editors.Create(ProbeEditorPlugin.Id);

            var error = Assert.Throws<InvalidOperationException>(() => _editors.CreateFromFile(File(@"db\broken.probe"), null));

            Assert.That(error!.Message, Does.Contain("broken.probe"));
            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { empty }));
            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created" }));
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

        [Test]
        public void TheCurrentEditor_IsTheSelectedTabs_AndThereIsNoneWithoutTabs()
        {
            Assert.That(_editors.GetCurrentEditor(), Is.Null);

            var text = _editors.CreateFromFile(File(@"db\a.xml"), SharedEditorsPlugin.TextEditor);
            var probe = _editors.CreateFromFile(File(@"db\a.xml"), ProbeEditorPlugin.Id);
            Assert.That(_editors.GetCurrentEditor(), Is.SameAs(probe));

            _editors.SetEditorAsCurrent(text);
            Assert.That(_editors.GetCurrentEditor(), Is.SameAs(text));

            _editors.CloseAllEditors(text);
            Assert.That(_editors.GetCurrentEditor(), Is.Null);
        }

        [Test]
        public void AFileThatFailsToLoad_LeavesNoEditorBehind_AndTheErrorReachesTheCaller()
        {
            var scopesBefore = _scopes.GetEditorHandles().Count;

            var error = Assert.Throws<InvalidOperationException>(() => _editors.CreateFromFile(File(@"db\broken.probe"), null));

            Assert.That(error.Message, Does.Contain(@"db\broken.probe"));
            Assert.That(error.InnerException, Is.InstanceOf<System.IO.InvalidDataException>());
            Assert.That(_editors.CurrentEditorsList, Is.Empty);
            Assert.That(_scopes.GetEditorHandles(), Has.Count.EqualTo(scopesBefore));
            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created", "close", "dispose" }));
        }

        [Test]
        public void AnEditorWhoseSetupFails_LeavesNoEditorBehind()
        {
            var scopesBefore = _scopes.GetEditorHandles().Count;

            Assert.Throws<InvalidOperationException>(() => _editors.Create(ProbeEditorPlugin.Id, _ => throw new InvalidOperationException()));

            Assert.That(_editors.CurrentEditorsList, Is.Empty);
            Assert.That(_scopes.GetEditorHandles(), Has.Count.EqualTo(scopesBefore));
            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created", "close", "dispose" }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AFileAddedOverAnOpenOne_IsLoaded_AfterAskingAboutUnsavedChanges(bool unsaved)
        {
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            var editor = (ProbeEditor)_editors.CreateFromFile(File(@"db\good.probe"), null);
            editor.HasUnsavedChanges = unsaved;
            var newFile = new PackFile("good.probe", Source("new"));

            _runner.PackFileService.AddFilesToPack(_mod, [new NewPackFileEntry("db", newFile)]);

            Assert.That(editor.IsDisposed, Is.True);
            Assert.That(((ProbeEditor)_editors.CurrentEditorsList.Single()).CurrentFile, Is.SameAs(newFile));
            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(unsaved ? 1 : 0));
        }

        [Test]
        public void ClosingATab_ClosesTheEditorBeforeDisposingItsScope()
        {
            var editor = _editors.CreateFromFile(File(@"db\good.probe"), null);

            _editors.CloseEditor(editor);

            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created", "close", "dispose" }));
            Assert.That(_scopes.GetEditorHandles(), Does.Not.Contain(editor));
        }

        [Test]
        public void ClosingThePackOfAnOpenFile_ClosesTheEditorBeforeDisposingItsScope()
        {
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            _editors.CreateFromFile(File(@"db\good.probe"), null);

            _runner.PackFileService.UnloadPackContainer(_mod);

            Assert.That(_editors.CurrentEditorsList, Is.Empty);
            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created", "close", "dispose" }));
        }

        [Test]
        public void ARefusalToCloseAPack_KeepsItsEditors_WhoeverRefuses()
        {
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            var editor = _editors.CreateFromFile(File(@"db\good.probe"), null);
            _runner.ServiceProvider.GetRequiredService<IGlobalEventHub>().Register<BeforePackFileContainerRemovedEvent>(this, e => e.AllowClose = false);

            _runner.PackFileService.UnloadPackContainer(_mod);

            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { editor }));
            Assert.That(_runner.PackFileService.GetAllPackfileContainers(), Does.Contain(_mod));
        }

        [Test]
        public void AnEditorThatFailsToClose_IsStillDisposed_AndTheOthersStillClose()
        {
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            var failing = (ProbeEditor)_editors.CreateFromFile(File(@"db\good.probe"), null);
            failing.FailToClose = true;
            var text = _editors.CreateFromFile(File(@"db\a.xml"), SharedEditorsPlugin.TextEditor);

            _runner.PackFileService.UnloadPackContainer(_mod);

            Assert.That(failing.IsDisposed, Is.True);
            Assert.That(_editors.CurrentEditorsList, Is.Empty);
            Assert.That(_scopes.GetEditorHandles(), Does.Not.Contain(failing).And.Not.Contain(text));
        }

        (System.Windows.Window Window, ProbeEditor Editor) OpenInWindow()
        {
            var window = _editors.CreateWindow(File(@"db\good.probe"))!;
            return (window, (ProbeEditor)window.DataContext);
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void ClosingAWindow_WithUnsavedChanges_Asks()
        {
            var answer = ShowMessageBoxResult.Cancel;
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(() => answer);
            var (window, editor) = OpenInWindow();
            editor.HasUnsavedChanges = true;

            window.Close();
            Assert.That(editor.IsDisposed, Is.False);
            Assert.That(_editors.HasUnsavedChanges(), Is.True, "exiting asks too");

            answer = ShowMessageBoxResult.OK;
            window.Close();
            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created", "close", "dispose" }));
            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(2));
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void AFileOpenInAWindow_IsReloaded_WhenAnotherProgramChangesIt()
        {
            var (window, editor) = OpenInWindow();

            _runner.ServiceProvider.GetRequiredService<IGlobalEventHub>().PublishGlobalEvent(new PackFileContainerFilesChangedOnDiskEvent(_mod, [editor.CurrentFile]));

            Assert.That(editor.IsDisposed, Is.True);
            Assert.That(window.DataContext, Is.InstanceOf<ProbeEditor>().And.Not.SameAs(editor));
            var reloaded = (ProbeEditor)window.DataContext;
            window.Close();
            Assert.That(reloaded.IsDisposed, Is.True);
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void DeletingAFileOpenInAWindow_ClosesTheWindow()
        {
            var (window, editor) = OpenInWindow();
            var closed = false;
            window.Closed += (_, _) => closed = true;

            _runner.PackFileService.DeleteFile(_mod, editor.CurrentFile);

            Assert.That(closed, Is.True);
            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created", "close", "dispose" }));
        }

        [Test]
        public void ExitingWithAnEditorOpen_DisposesIt()
        {
            _editors.CreateFromFile(File(@"db\good.probe"), null);

            _runner.Dispose();

            Assert.That(ProbeEditor.Log, Is.EqualTo(new[] { "created", "dispose" }));
        }
    }

    // An editor for .probe files (and .xml when asked for by id) that records its lifecycle
    public class ProbeEditor : IReusableFileEditor, ISaveEditor, IDisposable
    {
        public const string Broken = "broken";
        public static readonly List<string> Log = [];

        public ProbeEditor() => Log.Add("created");

        public string DisplayName { get; set; } = "Probe";
        public PackFile CurrentFile { get; private set; } = null!;
        public bool IsEmpty => CurrentFile == null && !HasUnsavedChanges;

        public void LoadFile(PackFile file)
        {
            if (Encoding.UTF8.GetString(file.DataSource.ReadData()) == Broken)
                throw new System.IO.InvalidDataException($"{file.Name} is broken");
            CurrentFile = file;
            DisplayName = file.Name;
        }

        public bool HasUnsavedChanges { get; set; }
        public bool Save() => true;

        public bool IsDisposed { get; private set; }
        public bool FailToClose { get; set; }
        public void Close()
        {
            Log.Add(IsDisposed ? "close after dispose" : "close");
            if (FailToClose)
                throw new InvalidOperationException("Failed to close");
        }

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
