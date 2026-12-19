using AssetEditor.UiCommands;
using Moq;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;

namespace E2EVerification
{
    // Create project from Packfile checks the project folder before writing anything (issue #408)
    public class ImportPackAsProjectTests
    {
        string _dir = null!;

        [SetUp]
        public void Setup() => _dir = Path.Combine(Path.GetTempPath(), "ImportPackAsProject_" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        [Test]
        public void A_new_or_empty_folder_is_fine()
        {
            Assert.That(ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, [@"variantmeshes\a.rigid_model_v2"]), Is.Null);
            Directory.CreateDirectory(_dir);
            Assert.That(ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, [@"variantmeshes\a.rigid_model_v2"]), Is.Null);
        }

        // The #408 crash: a mods folder already holding a loose model the pack needs as a folder name
        [Test]
        public void A_folder_with_files_in_it_is_refused()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, "spartacus_definitife_leather.rigid_model_v2"), "");

            var problem = ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, [@"spartacus_definitife_leather.rigid_model_v2\x.dds"]);

            Assert.That(problem, Does.Contain("already has files"));
        }

        [Test]
        public void Forward_slashes_in_the_pack_are_fine()
        {
            Assert.That(ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, ["variantmeshes/a.rigid_model_v2"]), Is.Null);
        }

        [Test]
        public void A_pack_with_a_file_and_a_folder_of_one_name_is_refused()
        {
            var problem = ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, ["models/thing", @"models\Thing\inner.dds", "other.txt"]);

            Assert.That(problem, Does.Contain(@"models\thing"));
            Assert.That(problem, Does.Not.Contain("other.txt"));
        }

        // A pack made from a whole project folder in another program has the project file in it
        [Test]
        public void A_project_file_in_the_pack_is_left_out()
        {
            var paths = new[] { "aeproject.json", "other.aeproj", @"db\units.tsv", @"other_project\aeproject.json" };
            var pack = new Mock<IPackFileContainer>();
            pack.Setup(x => x.GetAllFiles()).Returns(paths.ToDictionary(x => x, x => new PackFile(Path.GetFileName(x), new MemorySource([1]))));

            var files = ImportPackAsAsProjectCommand.GetFilesToImport(pack.Object);

            Assert.That(files.Keys, Is.EquivalentTo(new[] { @"db\units.tsv", @"other_project\aeproject.json" }));
        }

        [TestCase(@"..\escaped.txt")]
        [TestCase(@"data\..\..\escaped.txt")]
        [TestCase(@"c:\windows\escaped.txt")]
        [TestCase(@"\escaped.txt")]
        [TestCase(@"data\..\moved.txt")]
        [TestCase(@"data.\renamed.txt")]
        [TestCase("hidden:stream.txt")]
        public void A_pack_with_a_file_that_would_be_written_elsewhere_is_refused(string path)
        {
            var problem = ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, [path, "other.txt"]);

            Assert.That(problem, Does.Contain(path));
            Assert.That(problem, Does.Not.Contain("other.txt"));
        }
    }
}
