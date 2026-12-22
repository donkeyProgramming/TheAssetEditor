using Editors.Audio;
using Editors.Audio.AudioEditor.Presentation;
using Editors.Audio.AudioEditor.Presentation.AudioFilesExplorer;
using Editors.Audio.AudioEditor.Presentation.Shared.Models;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Test.TestingUtility.Shared;

namespace Test.Audio
{
    // The list of .wav files follows the active pack or project
    [Apartment(ApartmentState.STA)]
    internal class AudioFilesExplorerTests
    {
        AssetEditorTestRunner _runner = null!;
        IPackFileContainer _mod = null!;
        AudioFilesExplorerViewModel _explorer = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new AudioEditorPlugin()]);
            _runner.CreateCaContainer();
            _mod = _runner.CreateEmptyPackFile("mod", true);
            _runner.PackFileService.AddFilesToPack(_mod, [
                new NewPackFileEntry(@"audio\a", PackFile.CreateFromBytes("one.wav", [1])),
                new NewPackFileEntry(@"audio\b", PackFile.CreateFromBytes("two.wav", [1]))]);
            _explorer = ((AudioEditorViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(AudioEditorPlugin.AudioEditor)).AudioFilesExplorerViewModel;
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        List<string> ListedFiles()
        {
            return Files(_explorer.AudioFilesTree).Order().ToList();

            static IEnumerable<string> Files(IEnumerable<AudioFilesTreeNode> nodes) =>
                nodes.SelectMany(x => x.Type == AudioFilesTreeNodeType.WavFile ? [x.FilePath] : Files(x.Children));
        }

        [Test]
        public void DeletedFiles_AreNoLongerListed()
        {
            Assert.That(ListedFiles(), Is.EqualTo(new[] { @"audio\a\one.wav", @"audio\b\two.wav" }));

            _runner.PackFileService.DeleteFile(_mod, _mod.FindFile(@"audio\a\one.wav")!);
            Assert.That(ListedFiles(), Is.EqualTo(new[] { @"audio\b\two.wav" }));

            _runner.PackFileService.DeleteFolder(_mod, @"audio\b");
            Assert.That(ListedFiles(), Is.Empty);
        }

        [Test]
        public void ARenamedFolder_IsListedUnderItsNewName()
        {
            _runner.PackFileService.RenameDirectory(_mod, @"audio\a", "c");

            Assert.That(ListedFiles(), Is.EqualTo(new[] { @"audio\b\two.wav", @"audio\c\one.wav" }));
        }

        [Test]
        public void WithNoActivePackOrProject_NothingIsListed()
        {
            _runner.PackFileService.SetActiveContainer(null);

            Assert.That(ListedFiles(), Is.Empty);
            Assert.That(_explorer.IsImportWavFilesButtonEnabled, Is.False);
        }
    }
}
