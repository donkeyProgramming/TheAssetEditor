using AssetEditor.UiCommands;
using Shared.Core.PackFiles.Utility;

namespace E2EVerification
{
    // Create project from Packfile checks the project folder before writing anything (issue #408), and leaves out the files
    // a folder can't hold
    public class ImportPackAsProjectTests
    {
        private const string ProjectFileName = "mymod.aeproj";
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
            Assert.That(ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, ProjectFileName, [@"variantmeshes\a.rigid_model_v2"]), Is.Null);
            Directory.CreateDirectory(_dir);
            Assert.That(ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, ProjectFileName, [@"variantmeshes\a.rigid_model_v2"]), Is.Null);
        }

        // The #408 crash: a mods folder already holding a loose model the pack needs as a folder name
        [Test]
        public void A_folder_with_files_in_it_is_refused()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, "spartacus_definitife_leather.rigid_model_v2"), "");

            var problem = ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, ProjectFileName, [@"spartacus_definitife_leather.rigid_model_v2\x.dds"]);

            Assert.That(problem, Does.Contain("already has files"));
        }

        // A pack made from a whole project folder in another program has project files in it, which are ordinary files of
        // the new project, unless one would be overwritten by its own
        [Test]
        public void A_project_file_in_the_pack_is_fine_unless_it_has_the_new_ones_name()
        {
            Assert.That(ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, ProjectFileName, ["aeproject.json", "other.aeproj"]), Is.Null);
            Assert.That(ImportPackAsAsProjectCommand.FindDestinationProblem(_dir, ProjectFileName, ["MyMod.aeproj"]), Does.Contain(ProjectFileName));
        }

        [Test]
        public void Forward_slashes_in_the_pack_are_fine()
        {
            Assert.That(PackExportService.FindPathsFolderCantHold(_dir, ["variantmeshes/a.rigid_model_v2"]), Is.Empty);
        }

        // As on disk, the folder stays and the file goes
        [Test]
        public void A_file_with_the_name_of_a_folder_is_left_out()
        {
            var leftOut = PackExportService.FindPathsFolderCantHold(_dir, ["models/thing", @"models\Thing\inner.dds", "other.txt"]);

            Assert.That(leftOut, Is.EqualTo(new[] { "models/thing" }));
        }

        [TestCase(@"..\escaped.txt")]
        [TestCase(@"data\..\..\escaped.txt")]
        [TestCase(@"c:\windows\escaped.txt")]
        [TestCase(@"\escaped.txt")]
        [TestCase(@"data\..\moved.txt")]
        [TestCase(@"data.\renamed.txt")]
        [TestCase("hidden:stream.txt")]
        [TestCase("nul")]
        public void A_file_that_would_be_written_elsewhere_or_under_another_name_is_left_out(string path)
        {
            var leftOut = PackExportService.FindPathsFolderCantHold(_dir, [path, "other.txt"]);

            Assert.That(leftOut, Is.EqualTo(new[] { path }));
        }
    }
}
