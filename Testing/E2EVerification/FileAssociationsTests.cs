using AssetEditor.Services;
using Microsoft.Win32;

namespace E2EVerification
{
    // Double-clicking a project file or pack. Uses a registry key of its own, so the computer's real file types aren't changed.
    public class FileAssociationsTests
    {
        private string _keyPath = null!;
        private string _folder = null!;
        private string _executablePath = null!;
        private RegistryKey _classes = null!;
        private RegistryKey _choices = null!;
        private RegistryKey _machineClasses = null!;

        [SetUp]
        public void Setup()
        {
            var name = "FileAssociations_" + Guid.NewGuid().ToString("N");
            _keyPath = @"Software\AssetEditorTests_" + name;
            _classes = Registry.CurrentUser.CreateSubKey(_keyPath + @"\Classes");
            _choices = Registry.CurrentUser.CreateSubKey(_keyPath + @"\Choices");
            _machineClasses = Registry.CurrentUser.CreateSubKey(_keyPath + @"\MachineClasses");
            _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), name)).FullName;
            _executablePath = CreateExecutable("AssetEditor.exe");
        }

        [TearDown]
        public void TearDown()
        {
            _classes.Dispose();
            _choices.Dispose();
            _machineClasses.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(_keyPath);
            Directory.Delete(_folder, true);
        }

        private string CreateExecutable(string name)
        {
            var path = Path.Combine(_folder, name);
            File.WriteAllText(path, "");
            return path;
        }

        private string? Read(string keyPath)
        {
            using var key = _classes.OpenSubKey(keyPath);
            return key?.GetValue(null) as string;
        }

        private string? Command => Read(FileAssociations.Project.FileType + @"\shell\open\command");

        [Test]
        public void Project_files_open_in_AssetEditor()
        {
            Assert.That(FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath), Is.True);

            Assert.That(Read(".aeproj"), Is.EqualTo(FileAssociations.Project.FileType));
            Assert.That(Command, Is.EqualTo($"\"{_executablePath}\" \"%1\""));
            Assert.That(Read(FileAssociations.Project.FileType + @"\DefaultIcon"), Is.EqualTo($"\"{_executablePath}\",0"));
        }

        [Test]
        public void Another_AssetEditor_that_still_exists_is_left_alone()
        {
            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            Assert.That(FileAssociations.Register(_classes, _machineClasses, _choices, CreateExecutable("Other.exe")), Is.False);
            Assert.That(Command, Does.Contain(_executablePath));
        }

        [Test]
        public void An_AssetEditor_that_was_moved_is_replaced()
        {
            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);
            File.Delete(_executablePath);
            var movedPath = CreateExecutable("Moved.exe");

            Assert.That(FileAssociations.Register(_classes, _machineClasses, _choices, movedPath), Is.True);
            Assert.That(Command, Does.Contain(movedPath));
        }

        [Test]
        public void Another_program_stays_the_one_that_opens_project_files()
        {
            using (var extension = _classes.CreateSubKey(".aeproj"))
                extension.SetValue(null, "another_program");

            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            Assert.That(Read(".aeproj"), Is.EqualTo("another_program"));
            using var openWith = _classes.OpenSubKey(@".aeproj\OpenWithProgids");
            Assert.That(openWith?.GetValueNames(), Does.Contain(FileAssociations.Project.FileType));
        }

        [Test]
        public void Removing_AssetEditor_leaves_nothing_until_it_registers_again()
        {
            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            FileAssociations.Unregister(_classes, _choices);

            Assert.That(Command, Is.Null);
            Assert.That(Read(".aeproj"), Is.Null);
            using (var openWith = _classes.OpenSubKey(@".aeproj\OpenWithProgids"))
                Assert.That(openWith?.GetValueNames(), Is.Empty);
            Assert.That(FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath), Is.True);
        }

        [Test]
        public void Removing_AssetEditor_keeps_another_program()
        {
            using (var extension = _classes.CreateSubKey(".aeproj"))
                extension.SetValue(null, "another_program");
            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            FileAssociations.Unregister(_classes, _choices);

            Assert.That(Read(".aeproj"), Is.EqualTo("another_program"));
        }

        [TestCase("UserChoice", "UserChoice")]
        [TestCase("UserChoiceLatest", @"UserChoiceLatest\ProgId")]
        public void Removing_AssetEditor_forgets_that_it_was_always_to_be_used(string choice, string fileTypeKey)
        {
            Choose(fileTypeKey, FileAssociations.Project.FileType);

            FileAssociations.Unregister(_classes, _choices);

            using var extension = _choices.OpenSubKey(".aeproj");
            Assert.That(extension?.GetSubKeyNames(), Does.Not.Contain(choice));
        }

        [TestCase("UserChoice", "UserChoice")]
        [TestCase("UserChoiceLatest", @"UserChoiceLatest\ProgId")]
        public void Removing_AssetEditor_keeps_the_choice_of_another_program(string choice, string fileTypeKey)
        {
            Choose(fileTypeKey, "another_program");

            FileAssociations.Unregister(_classes, _choices);

            using var extension = _choices.OpenSubKey(".aeproj");
            Assert.That(extension?.GetSubKeyNames(), Does.Contain(choice));
        }

        // Picking a program by hand makes Windows' own file types, which can point to another copy of AssetEditor
        [TestCase(@"Applications\AssetEditor.exe")]
        [TestCase("aeproj_auto_file")]
        public void Removing_AssetEditor_removes_a_copy_the_user_picked(string fileType)
        {
            using (var command = _classes.CreateSubKey(fileType + @"\shell\open\command"))
                command.SetValue(null, "\"C:\\Old\\AssetEditor.exe\" \"%1\"");
            using (var extension = _classes.CreateSubKey(".aeproj"))
                extension.SetValue(null, fileType);
            using (var openWith = _choices.CreateSubKey(@".aeproj\OpenWithProgids"))
                openWith.SetValue(fileType, "");
            Choose("UserChoice", fileType);

            FileAssociations.Unregister(_classes, _choices);

            Assert.That(Read(".aeproj"), Is.Null);
            using var choice = _choices.OpenSubKey(".aeproj");
            Assert.That(choice?.GetSubKeyNames(), Does.Not.Contain("UserChoice"));
            using var remaining = choice?.OpenSubKey("OpenWithProgids");
            Assert.That(remaining?.GetValueNames(), Is.Empty);
        }

        [Test]
        public void Removing_AssetEditor_keeps_the_other_programs_used_before()
        {
            using var programs = _choices.CreateSubKey(@".aeproj\OpenWithList");
            programs.SetValue("a", "AssetEditor.exe");
            programs.SetValue("b", "Code.exe");
            programs.SetValue("MRUList", "ab");

            FileAssociations.Unregister(_classes, _choices);

            Assert.That(programs.GetValueNames(), Is.EquivalentTo(new[] { "b", "MRUList" }));
            Assert.That(programs.GetValue("MRUList"), Is.EqualTo("b"));
        }

        private void Choose(string fileTypeKey, string fileType)
        {
            using var key = _choices.CreateSubKey(@".aeproj\" + fileTypeKey);
            key.SetValue("ProgId", fileType);
        }

        [Test]
        public void Removing_AssetEditor_when_it_is_not_registered_does_nothing() =>
            Assert.That(() => FileAssociations.Unregister(_classes, _choices), Throws.Nothing);

        [TestCase(@"C:\Mods\my mod.aeproj", @"C:\Mods\my mod.aeproj")]
        [TestCase(@"C:\Mods\MY_MOD.AEPROJ", @"C:\Mods\MY_MOD.AEPROJ")]
        [TestCase(@"C:\Mods\my_mod.pack", @"C:\Mods\my_mod.pack")]
        [TestCase(@"C:\Mods\MY_MOD.PACK", @"C:\Mods\MY_MOD.PACK")]
        [TestCase(@"C:\Mods\my_mod.txt", null)]
        [TestCase("--no-plugins", null)]
        public void Only_a_project_file_or_pack_is_opened_at_startup(string argument, string? expectedPath) =>
            Assert.That(FileAssociations.FindFile([argument]), Is.EqualTo(expectedPath));

        [Test]
        public void The_file_is_found_among_other_arguments() =>
            Assert.That(FileAssociations.FindFile(["--no-plugins", @"C:\Mods\my_mod.aeproj"]), Is.EqualTo(@"C:\Mods\my_mod.aeproj"));

        private string? PackCommand => Read(FileAssociations.Pack.FileType + @"\shell\open\command");

        [Test]
        public void Packs_open_in_AssetEditor_when_no_other_program_does()
        {
            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            Assert.That(Read(".pack"), Is.EqualTo(FileAssociations.Pack.FileType));
            Assert.That(PackCommand, Is.EqualTo($"\"{_executablePath}\" \"%1\""));
        }

        // RPFM, for example, set by the user with Always, by its own registration or for every user of the computer
        [TestCase("UserChoice")]
        [TestCase(@"UserChoiceLatest\ProgId")]
        public void A_program_the_user_chose_for_packs_is_kept(string fileTypeKey)
        {
            using (var key = _choices.CreateSubKey(@".pack\" + fileTypeKey))
                key.SetValue("ProgId", @"Applications\rpfm_ui.exe");

            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            Assert.That(Read(".pack"), Is.Null);
            using var openWith = _classes.OpenSubKey(@".pack\OpenWithProgids");
            Assert.That(openWith?.GetValueNames(), Does.Contain(FileAssociations.Pack.FileType));
        }

        [Test]
        public void A_program_registered_for_packs_is_kept()
        {
            using (var extension = _classes.CreateSubKey(".pack"))
                extension.SetValue(null, "rpfm_pack");

            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            Assert.That(Read(".pack"), Is.EqualTo("rpfm_pack"));
        }

        [Test]
        public void A_program_registered_for_packs_for_every_user_is_kept()
        {
            using (var extension = _machineClasses.CreateSubKey(".pack"))
                extension.SetValue(null, "rpfm_pack");

            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            Assert.That(Read(".pack"), Is.Null);
        }

        [Test]
        public void Removing_AssetEditor_keeps_the_program_chosen_for_packs()
        {
            using (var key = _choices.CreateSubKey(@".pack\UserChoice"))
                key.SetValue("ProgId", @"Applications\rpfm_ui.exe");
            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            FileAssociations.Unregister(_classes, _choices);

            Assert.That(PackCommand, Is.Null);
            using (var openWith = _classes.OpenSubKey(@".pack\OpenWithProgids"))
                Assert.That(openWith?.GetValueNames(), Is.Empty);
            using var choice = _choices.OpenSubKey(@".pack\UserChoice");
            Assert.That(choice?.GetValue("ProgId"), Is.EqualTo(@"Applications\rpfm_ui.exe"));
        }

        [Test]
        public void Removing_AssetEditor_removes_it_as_the_program_for_packs()
        {
            FileAssociations.Register(_classes, _machineClasses, _choices, _executablePath);

            FileAssociations.Unregister(_classes, _choices);

            Assert.That(Read(".pack"), Is.Null);
            Assert.That(PackCommand, Is.Null);
        }
    }
}
