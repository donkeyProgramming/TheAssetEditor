using Editors.Reports.DeepSearch;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;

namespace E2EVerification
{
    public class DeepSearchTests
    {
        private string _dir = null!;
        private AppTestRunner _runner = null!;

        [SetUp]
        public void Setup()
        {
            _dir = Directory.CreateTempSubdirectory("DeepSearch_").FullName;
            _runner = new AppTestRunner();
            _runner.CreateCaContainer();
        }

        [TearDown]
        public void TearDown()
        {
            _runner.Dispose();
            Directory.Delete(_dir, true);
        }

        private List<string> Search(string text) => _runner.ServiceProvider.GetRequiredService<DeepSearchReport>().DeepSearch(text, false);

        [Test]
        public void Finds_text_in_projects_and_unsaved_files()
        {
            File.WriteAllText(Path.Combine(_dir, "file.txt"), "a Needle here");
            _runner.LoadFolderPackFile(_dir);
            var pack = _runner.CreateOutputPack();
            _runner.PackFileService.AddFilesToPack(pack, [
                new NewPackFileEntry("data", PackFile.CreateFromASCII("with.txt", "needle")),
                new NewPackFileEntry("data", PackFile.CreateFromASCII("without.txt", "hay"))]);

            Assert.That(Search("needle"), Is.EquivalentTo(new[] { _dir, "TestOutput" }));
        }

        [Test]
        public void Finds_text_in_game_packs_and_in_a_pack_as_it_is_now()
        {
            var gamePackPath = SavePack("game.pack");
            var modPath = SavePack("mod.pack");
            _runner.LoadPackFile(gamePackPath, createOutputPackFile: false, loadAsGamePack: true);
            _runner.LoadPackFile(modPath, createOutputPackFile: false);
            Assert.That(Search("needle"), Is.EquivalentTo(new[] { gamePackPath, modPath }));

            var mod = _runner.PackFileService.GetAllPackfileContainers().Single(x => x.SystemFilePath == modPath);
            _runner.PackFileService.SetEditablePack(mod);
            _runner.PackFileService.SaveFile(mod.FindFile(@"data\file.txt")!, "pin"u8.ToArray());

            Assert.That(Search("needle"), Is.EqualTo(new[] { gamePackPath }));
            Assert.That(Search("pin"), Is.EqualTo(new[] { modPath }));
        }

        private string SavePack(string name)
        {
            var path = Path.Combine(_dir, name);
            var pack = _runner.CreateEmptyPackFile(name, false);
            _runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("data", PackFile.CreateFromASCII("file.txt", "needle"))]);
            _runner.PackFileService.SavePackContainer(pack, path, false);
            _runner.PackFileService.UnloadPackContainer(pack);
            return path;
        }
    }
}
