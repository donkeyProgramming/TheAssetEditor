using System.Text.Json.Serialization;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.Models
{
    /// <summary>The .aeproj a project is opened with. The project is the folder it is in, and it gives the project its name and settings.
    /// It is not one of the project's files.</summary>
    public class AssetEditorProjectFile : PackFileSettings
    {
        public const string Extension = ".aeproj";
        /// <summary>What projects had before 0.82. A .aeproj is made from it when the project is
        /// opened, and it is kept for older versions.</summary>
        public const string OldFileName = "aeproject.json";
        /// <summary>Raised when an older AssetEditor would misread the file, so that it refuses the project instead.</summary>
        public const int CurrentVersion = 1;

        private List<string> _dependencies = [];
        private List<string> _packIgnoredPaths = [];
        private List<string> _projectExcludedPaths = [".git"];

        [JsonPropertyOrder(-5)]
        public int Version { get; set; } = CurrentVersion;

        // What the built pack gets in its header. A .pack keeps its own in PFHeader.
        [JsonPropertyOrder(-3)]
        public PackFileType PackFileType { get; set; } = PackFileType.MOD;
        // The built pack's files are encrypted, as some of the game's own packs' are
        [JsonPropertyOrder(-3)]
        public bool IsEncrypted { get; set; }
        public List<string> Dependencies { get => _dependencies; set => _dependencies = value ?? []; }

        /// <summary>Files that are in the project but not put into its built pack.</summary>
        public List<string> PackIgnoredPaths { get => _packIgnoredPaths; set => _packIgnoredPaths = NormaliseFiles(value); }

        /// <summary>Files and folders that are not loaded at all: they are not in the tree, not watched and not packed. Defaults
        /// to .git, so a project kept in git does not pack its history.</summary>
        public List<string> ProjectExcludedPaths { get => _projectExcludedPaths; set => _projectExcludedPaths = value ?? []; }

        public static bool HasProjectFileName(string relativePath)
        {
            var path = PathNormalization.NormalizeFileName(relativePath).TrimStart('\\');
            return path.Contains('\\') == false && (path == OldFileName || Path.GetExtension(path) == Extension);
        }

        public static bool IsOld(string path) => string.Equals(Path.GetFileName(path), OldFileName, StringComparison.OrdinalIgnoreCase);

        // The header's other flags are left out: an encrypted file list and timestamps can't be written
        public void CopyPackHeader(IPackFileContainer pack)
        {
            if (pack is not PackFileContainer packFileContainer)
                throw new ArgumentException($"'{pack.Name}' isn't a .pack, so it has no header to copy from.", nameof(pack));

            PackFileType = packFileContainer.Header.PackFileType;
            IsEncrypted = packFileContainer.Header.HasEncryptedData;
            Dependencies = [.. packFileContainer.Header.DependantFiles];
        }

        public bool IsIgnoredByPack(string relativePath) => PackIgnoredPaths.Contains(PathNormalization.NormalizeFileName(relativePath), StringComparer.OrdinalIgnoreCase);

        public bool IsExcludedFromProject(string relativePath)
        {
            var path = PathNormalization.NormalizeFileName(relativePath).Trim('\\');
            foreach (var excluded in ProjectExcludedPaths)
            {
                var entry = PathNormalization.NormalizeFileName(excluded).Trim('\\');
                if (entry.Length != 0 && (path == entry || path.StartsWith(entry + "\\", StringComparison.Ordinal)))
                    return true;
            }
            return false;
        }

        private static List<string> NormaliseFiles(IEnumerable<string>? files)
        {
            return (files ?? [])
                .Where(x => string.IsNullOrWhiteSpace(x) == false)
                .Select(PathNormalization.NormalizeFileName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
