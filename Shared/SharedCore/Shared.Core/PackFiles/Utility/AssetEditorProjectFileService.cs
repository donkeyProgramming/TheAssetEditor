using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.Utility
{
    public class AssetEditorProjectFileService(IFileSystemAccess fileSystemAccess)
    {
        private static readonly JsonSerializerOptions s_jsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly IFileSystemAccess _fileSystemAccess = fileSystemAccess;

        /// <summary>The project files in a folder. The old one only counts when there is no other.</summary>
        public List<string> Find(string folderPath)
        {
            var files = _fileSystemAccess.DirectoryGetFiles(folderPath, "*" + AssetEditorProjectFile.Extension, SearchOption.TopDirectoryOnly).ToList();
            var oldPath = Path.Combine(folderPath, AssetEditorProjectFile.OldFileName);
            if (files.Count == 0 && _fileSystemAccess.FileExists(oldPath))
                files.Add(oldPath);
            return files;
        }

        /// <summary>Where a project file named after its folder goes.</summary>
        public static string GetDefaultPath(string folderPath)
        {
            var name = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            // The root of a drive has no name
            return GetPath(folderPath, string.IsNullOrWhiteSpace(name) ? "project" : name);
        }

        public static string GetPath(string folderPath, string projectName) => Path.Combine(folderPath, projectName + AssetEditorProjectFile.Extension);

        public AssetEditorProjectFile Load(string path) => Deserialize(Read(path), path);

        public void Save(string path, AssetEditorProjectFile projectFile) =>
            _fileSystemAccess.FileWriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(projectFile, s_jsonOptions));

        /// <summary>Makes a new project file, named after the folder, with the settings of an old one, and returns its path. The old
        /// file is left as it was, so that AssetEditor 0.81 and older can still open the project.</summary>
        public string Update(string oldPath)
        {
            var json = Read(oldPath);
            // Older still: the output path and game had other names
            Rename(json, "SaveLocationPath", nameof(AssetEditorProjectFile.OutputPath));
            Rename(json, "OutputPackFilePath", nameof(AssetEditorProjectFile.OutputPath));
            Rename(json, "GameVersion", nameof(AssetEditorProjectFile.Game));
            Rename(json, "DependantFiles", nameof(AssetEditorProjectFile.Dependencies));
            Rename(json, "IgnoredFilesWhenSerializing", nameof(AssetEditorProjectFile.PackIgnoredPaths));
            Rename(json, "ExcludedPaths", nameof(AssetEditorProjectFile.ProjectExcludedPaths));

            var projectFile = Deserialize(json, oldPath);
            // Listed there by older versions, though it is never one of the project's files
            projectFile.PackIgnoredPaths.Remove(AssetEditorProjectFile.OldFileName);

            var newPath = GetDefaultPath(Path.GetDirectoryName(oldPath)!);
            try
            {
                Save(newPath, projectFile);
                return newPath;
            }
            catch
            {
                // Even half-written, it would be opened instead of the old one
                _fileSystemAccess.FileDelete(newPath);
                throw;
            }
        }

        private JsonObject Read(string path)
        {
            var text = Encoding.UTF8.GetString(_fileSystemAccess.FileReadAllBytes(path)).TrimStart('\uFEFF');
            return JsonNode.Parse(text) as JsonObject ?? throw new JsonException("The project file must contain a settings object.");
        }

        private static AssetEditorProjectFile Deserialize(JsonObject json, string path)
        {
            // Before the rest, which a newer version may have changed in a way that can't be read
            if (json[nameof(AssetEditorProjectFile.Version)] is JsonValue version && version.TryGetValue<int>(out var number) && number > AssetEditorProjectFile.CurrentVersion)
                throw new NewerProjectFileException(path);

            return json.Deserialize<AssetEditorProjectFile>(s_jsonOptions)!;
        }

        // Does nothing when the new name already has a value
        private static void Rename(JsonObject json, string oldName, string newName)
        {
            if (json.Remove(oldName, out var value) == false || value == null)
                return;

            var current = json[newName];
            if (current == null || (current is JsonValue text && text.TryGetValue<string>(out var content) && string.IsNullOrWhiteSpace(content)))
                json[newName] = value;
        }
    }
}
