using System.IO;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs
{
    /// <summary>What is filled in to make a project, and where that puts it.</summary>
    public class NewProjectDetails(AssetEditorProjectFileService projectFileService, IFileSystemAccess fileSystemAccess)
    {
        private static readonly string[] s_reservedNames = ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(x => new[] { "COM" + x, "LPT" + x })];

        private readonly AssetEditorProjectFileService _projectFileService = projectFileService;
        private readonly IFileSystemAccess _fileSystemAccess = fileSystemAccess;

        private string _name = string.Empty;
        private string _packfilePath = string.Empty;
        private string? _chosenOutputFolder;

        public bool IsFromPackfile { get; init; }

        /// <summary>The packfile whose files the project starts with. It gives the project its name, unless another was typed.</summary>
        public string PackfilePath
        {
            get => _packfilePath;
            set
            {
                if (Name.Length == 0 || Name == Path.GetFileNameWithoutExtension(_packfilePath))
                    Name = Path.GetFileNameWithoutExtension(value);
                _packfilePath = value;
            }
        }

        public string Name { get => _name; set => _name = value.Trim(); }
        public string Location { get; set; } = string.Empty;
        /// <summary>Whether the project gets a folder of its own in <see cref="Location"/>, or is <see cref="Location"/> itself.</summary>
        public bool CreatesFolder { get; set; } = true;
        public bool EnablePackFileCorruptionDetection { get; set; }

        public string FolderPath => CreatesFolder ? Path.Combine(Location, Name) : Location;
        public string FilePath => AssetEditorProjectFileService.GetPath(FolderPath, Name);
        public string OutputPath => Path.Combine(OutputFolder, Name + ".pack");

        /// <summary>Beside the project's folder until another is chosen, as a pack inside it would be packed as one of its files.</summary>
        public string OutputFolder
        {
            get => _chosenOutputFolder ?? (CreatesFolder ? Location : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Location)) ?? Location);
            set => _chosenOutputFolder = value;
        }

        private bool HasValidName =>
            Name.IndexOfAny(Path.GetInvalidFileNameChars()) == -1
            && Name.EndsWith('.') == false
            && s_reservedNames.Contains(Name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase) == false;

        /// <summary>The key of the message saying why the project can't be made, or null when it can.</summary>
        public string? FindProblem()
        {
            if (IsFromPackfile && PackfilePath.Length == 0)
                return "NewProjectWindow.NoPackfileSelected";
            if (Name.Length == 0)
                return "NewProjectWindow.NoName";
            if (HasValidName == false)
                return "NewProjectWindow.InvalidName";
            if (Location.Length == 0)
                return "NewProjectWindow.NoLocationSelected";
            if (CreatesFolder && (_fileSystemAccess.FileExists(FolderPath) || HasFiles(FolderPath)))
                return "NewProjectWindow.FolderAlreadyExists";
            if (CreatesFolder == false && _projectFileService.Find(FolderPath).Count > 0)
                return "NewProjectWindow.ProjectAlreadyExists";
            return null;
        }

        private bool HasFiles(string folderPath) => _fileSystemAccess.DirectoryExists(folderPath) && _fileSystemAccess.CreateDirectoryInfo(folderPath).EnumerateFileSystemInfos().Any();
    }
}
