using System.IO;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs;

namespace Shared.UiTest.BaseDialogs.StandardDialog.NewProject
{
    internal class NewProjectDetailsTests
    {
        private string _location = null!;

        [SetUp]
        public void Setup() => _location = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "NewProject_" + Guid.NewGuid().ToString("N"), "mods")).FullName;

        [TearDown]
        public void TearDown() => Directory.Delete(Path.GetDirectoryName(_location)!, true);

        private NewProjectDetails Create(string name = "my_mod")
        {
            var fileSystem = new FileSystemAccess();
            return new NewProjectDetails(new AssetEditorProjectFileService(fileSystem), fileSystem) { Name = name, Location = _location };
        }

        [Test]
        public void AProject_GetsAFolderWithItsName()
        {
            var project = Create(" my_mod ");

            Assert.That(project.FolderPath, Is.EqualTo(Path.Combine(_location, "my_mod")));
            Assert.That(project.FilePath, Is.EqualTo(Path.Combine(_location, "my_mod", "my_mod.aeproj")));
            Assert.That(project.OutputPath, Is.EqualTo(Path.Combine(_location, "my_mod.pack")));
            Assert.That(project.FindProblem(), Is.Null);
        }

        [Test]
        public void AFolderOfFiles_CanBeMadeAProjectOfAnotherName()
        {
            File.WriteAllText(Path.Combine(_location, "notes.txt"), "");
            var project = Create();
            project.CreatesFolder = false;

            Assert.That(project.FilePath, Is.EqualTo(Path.Combine(_location, "my_mod.aeproj")));
            Assert.That(project.OutputPath, Is.EqualTo(Path.Combine(Path.GetDirectoryName(_location)!, "my_mod.pack")));
            Assert.That(project.FindProblem(), Is.Null);
        }

        [Test]
        public void AChosenOutputFolder_IsKept()
        {
            var project = Create();
            project.OutputFolder = @"d:\out";
            project.CreatesFolder = false;
            project.Name = "renamed";

            Assert.That(project.OutputPath, Is.EqualTo(@"d:\out\renamed.pack"));
        }

        [Test]
        public void APackfile_GivesTheNameUntilAnotherIsTyped()
        {
            var fileSystem = new FileSystemAccess();
            var project = new NewProjectDetails(new AssetEditorProjectFileService(fileSystem), fileSystem) { IsFromPackfile = true, Location = _location };
            Assert.That(project.FindProblem(), Is.EqualTo("NewProjectWindow.NoPackfileSelected"));

            project.PackfilePath = @"c:\packs\first.pack";
            Assert.That(project.Name, Is.EqualTo("first"));
            Assert.That(project.FindProblem(), Is.Null);

            project.PackfilePath = @"c:\packs\second.pack";
            Assert.That(project.Name, Is.EqualTo("second"));

            project.Name = "typed";
            project.PackfilePath = @"c:\packs\third.pack";
            Assert.That(project.Name, Is.EqualTo("typed"));
        }

        [TestCase("", "NewProjectWindow.NoName")]
        [TestCase("  ", "NewProjectWindow.NoName")]
        [TestCase(@"..\outside", "NewProjectWindow.InvalidName")]
        [TestCase("a:b", "NewProjectWindow.InvalidName")]
        [TestCase("what?", "NewProjectWindow.InvalidName")]
        [TestCase("..", "NewProjectWindow.InvalidName")]
        [TestCase("my_mod.", "NewProjectWindow.InvalidName")]
        [TestCase("nul", "NewProjectWindow.InvalidName")]
        [TestCase("COM1.mod", "NewProjectWindow.InvalidName")]
        [TestCase("my mod v1.2", null)]
        [TestCase("战锤", null)]
        [TestCase("console", null)]
        public void TheName_HasToWorkAsAFileName(string name, string? expectedProblem) => Assert.That(Create(name).FindProblem(), Is.EqualTo(expectedProblem));

        [Test]
        public void ALocation_HasToBeSelected()
        {
            var project = Create();
            project.Location = "";

            Assert.That(project.FindProblem(), Is.EqualTo("NewProjectWindow.NoLocationSelected"));
        }

        [Test]
        public void AFolderToCreate_CanOnlyExistWhenItIsEmpty()
        {
            var folder = Directory.CreateDirectory(Path.Combine(_location, "my_mod")).FullName;
            Assert.That(Create().FindProblem(), Is.Null);

            File.WriteAllText(Path.Combine(folder, "notes.txt"), "");
            Assert.That(Create().FindProblem(), Is.EqualTo("NewProjectWindow.FolderAlreadyExists"));
        }

        [TestCase("other.aeproj")]
        [TestCase("aeproject.json")]
        public void AFolderThatIsAProjectAlready_IsRefused(string projectFile)
        {
            File.WriteAllText(Path.Combine(_location, projectFile), "{}");
            var project = Create();
            project.CreatesFolder = false;

            Assert.That(project.FindProblem(), Is.EqualTo("NewProjectWindow.ProjectAlreadyExists"));
        }
    }
}
