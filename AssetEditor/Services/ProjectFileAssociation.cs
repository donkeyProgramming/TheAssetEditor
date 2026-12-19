using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Shared.Core.PackFiles.Models;

namespace AssetEditor.Services
{
    /// <summary>Makes Windows open project files in AssetEditor when they are double-clicked. There is no installer to do it,
    /// so AssetEditor does it when it starts, for the current user, which doesn't need admin rights.</summary>
    public static class ProjectFileAssociation
    {
        public const string FileType = "AssetEditor.Project";
        private const string ExecutableName = "AssetEditor.exe";
        private const string FileTypeName = "Asset Editor Project";
        private const string ClassesPath = @"Software\Classes";
        // Where Windows remembers the program the user picked for each extension, with Always in its Open with window
        private const string ChoicesPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";
        private const string OpenWithPath = AssetEditorProjectFile.Extension + @"\OpenWithProgids";

        /// <summary>The project file AssetEditor was started with, if any.</summary>
        public static string? FindProjectFile(IEnumerable<string> arguments)
        {
            var path = arguments.FirstOrDefault(x => AssetEditorProjectFile.HasProjectFileName(Path.GetFileName(x)));
            return path == null ? null : Path.GetFullPath(path);
        }

        public static void Register()
        {
            if (Environment.ProcessPath is not string executablePath)
                return;

            using var classes = Registry.CurrentUser.CreateSubKey(ClassesPath);
            if (Register(classes, executablePath))
                NotifyWindows();
        }

        /// <summary>Until AssetEditor is next started, which registers it again.</summary>
        public static void Unregister()
        {
            using var classes = Registry.CurrentUser.CreateSubKey(ClassesPath);
            using var choices = Registry.CurrentUser.CreateSubKey(ChoicesPath);
            try
            {
                Unregister(classes, choices);
            }
            finally
            {
                NotifyWindows();
            }
        }

        /// <summary>Leaves alone another AssetEditor that still exists, and another program the user opens project files with.</summary>
        /// <returns>Whether anything was changed.</returns>
        public static bool Register(RegistryKey classes, string executablePath)
        {
            using var fileType = classes.CreateSubKey(FileType);
            if (fileType.GetValue("ExecutablePath") is string registeredPath && File.Exists(registeredPath))
                return false;

            fileType.SetValue(null, FileTypeName);
            using (var icon = fileType.CreateSubKey("DefaultIcon"))
                icon.SetValue(null, $"\"{executablePath}\",0");
            using (var command = fileType.CreateSubKey(@"shell\open\command"))
                command.SetValue(null, $"\"{executablePath}\" \"%1\"");

            using var extension = classes.CreateSubKey(AssetEditorProjectFile.Extension);
            using (var openWith = classes.CreateSubKey(OpenWithPath))
                openWith.SetValue(FileType, string.Empty);
            if (string.IsNullOrEmpty(extension.GetValue(null) as string))
                extension.SetValue(null, FileType);

            // Last, so that a registration that failed part of the way is done again
            fileType.SetValue("ExecutablePath", executablePath);
            return true;
        }

        /// <summary>Removes every AssetEditor from the programs project files are opened with: the registered one, and any the user
        /// picked in Windows. Another program, or the choice of one, stays.</summary>
        public static void Unregister(RegistryKey classes, RegistryKey choices)
        {
            using var extension = classes.OpenSubKey(AssetEditorProjectFile.Extension, writable: true);
            using var choice = choices.OpenSubKey(AssetEditorProjectFile.Extension, writable: true);
            // Read before the file types are removed, as they say which program they open
            var isDefault = IsAssetEditor(classes, extension?.GetValue(null) as string);
            // Windows 11 has the newer one, and may have both
            var isChoice = IsAssetEditor(classes, ReadFileType(choice, "UserChoice"));
            var isLatestChoice = IsAssetEditor(classes, ReadFileType(choice, @"UserChoiceLatest\ProgId"));

            RemoveFromOpenWith(classes, extension);
            RemoveFromOpenWith(classes, choice);
            RemoveFromRecentPrograms(choice);
            if (isDefault)
                extension!.DeleteValue(string.Empty);
            classes.DeleteSubKeyTree(FileType, throwOnMissingSubKey: false);

            // Last, as Windows protects them and may refuse
            if (isChoice)
                choice!.DeleteSubKey("UserChoice");
            if (isLatestChoice)
                choice!.DeleteSubKeyTree("UserChoiceLatest");
        }

        // Windows makes file types of its own for a program the user browsed to
        private static bool IsAssetEditor(RegistryKey classes, string? fileType)
        {
            if (string.IsNullOrEmpty(fileType))
                return false;
            if (fileType == FileType || fileType.Equals(@"Applications\" + ExecutableName, StringComparison.OrdinalIgnoreCase))
                return true;

            using var command = classes.OpenSubKey(fileType + @"\shell\open\command");
            return command?.GetValue(null) is string text && text.Contains(@"\" + ExecutableName, StringComparison.OrdinalIgnoreCase);
        }

        private static void RemoveFromOpenWith(RegistryKey classes, RegistryKey? extension)
        {
            using var openWith = extension?.OpenSubKey("OpenWithProgids", writable: true);
            if (openWith == null)
                return;

            foreach (var fileType in openWith.GetValueNames().Where(x => IsAssetEditor(classes, x)))
                openWith.DeleteValue(fileType);
        }

        // Each program has a letter, and MRUList holds the letters in the order they were last used
        private static void RemoveFromRecentPrograms(RegistryKey? choice)
        {
            using var programs = choice?.OpenSubKey("OpenWithList", writable: true);
            if (programs == null)
                return;

            foreach (var letter in programs.GetValueNames().Where(x => ExecutableName.Equals(programs.GetValue(x) as string, StringComparison.OrdinalIgnoreCase)))
            {
                programs.DeleteValue(letter);
                if (programs.GetValue("MRUList") is string order)
                    programs.SetValue("MRUList", order.Replace(letter, string.Empty));
            }
        }

        private static string? ReadFileType(RegistryKey? choice, string keyPath)
        {
            using var key = choice?.OpenSubKey(keyPath);
            return key?.GetValue("ProgId") as string;
        }

        private static void NotifyWindows() => SHChangeNotify(AssociationChanged, 0, IntPtr.Zero, IntPtr.Zero);

        private const int AssociationChanged = 0x08000000;

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
    }
}
