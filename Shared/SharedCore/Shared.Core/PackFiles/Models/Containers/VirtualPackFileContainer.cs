using Shared.Core.Games;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.Models.Containers;

internal sealed class VirtualPackFileContainer : IPackFileContainerInternal, IPackFileContainerPresentation, IDisposable
{
    private readonly Dictionary<string, PackFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<PackFile, string> _paths = new(ReferenceEqualityComparer.Instance);
    private bool _disposed;

    public string Name { get; }
    public bool IsReadOnly { get => true; set { if (!value) throw new InvalidOperationException("Virtual containers are read-only."); } }
    public bool IsCaPackFile { get => false; set { if (value) throw new InvalidOperationException("Virtual containers are not game packs."); } }
    public string? SystemFilePath => null;
    public PackFileSettings PackFileSettings { get; } = new();
    public PackFileContainerType ContainerType { get; }
    public bool ShowInFileExplorer { get; }

    public VirtualPackFileContainer(VirtualPackFileContainerOptions options, Game game)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Name);
        if (options.ContainerType is not (PackFileContainerType.ExternalReference or PackFileContainerType.Transient))
            throw new ArgumentOutOfRangeException(nameof(options), "Virtual containers must be ExternalReference or Transient.");
        if (!options.IsReadOnly)
            throw new ArgumentException("Virtual containers must be read-only.", nameof(options));
        Name = options.Name.Trim();
        ContainerType = options.ContainerType;
        ShowInFileExplorer = options.ShowInFileExplorer;
        PackFileSettings.Game = game;

        foreach (var entry in options.Files)
        {
            ArgumentNullException.ThrowIfNull(entry.PackFile);
            var path = PathNormalization.NormalizeFileName(
                string.IsNullOrEmpty(entry.DirectoyPath) ? entry.PackFile.Name : Path.Combine(entry.DirectoyPath, entry.PackFile.Name));
            if (string.IsNullOrWhiteSpace(path) || path.StartsWith('\\') || path.Split('\\').Any(segment => segment is ".." or "."))
                throw new InvalidDataException($"Invalid virtual-container path: '{path}'.");
            if (!_files.TryAdd(path, entry.PackFile))
                throw new InvalidDataException($"Duplicate virtual-container path: '{path}'.");
            _paths.Add(entry.PackFile, path);
        }
    }

    public void SaveSettings() { }
    public int GetFileCount() => _files.Count;
    public PackFile? FindFile(string path) => _files.TryGetValue(PathNormalization.NormalizeFileName(path), out var file) ? file : null;
    public bool ContainsFile(string path) => _files.ContainsKey(PathNormalization.NormalizeFileName(path));
    public string? GetFullPath(PackFile file) => _paths.TryGetValue(file, out var path) ? path : null;
    public Dictionary<string, PackFile> GetAllFiles() => new(_files, StringComparer.OrdinalIgnoreCase);
    public SortedDictionary<string, List<string>> GetAllFilesByFolder()
    {
        return PackFileSortHelper.BuildSortedFilesByFolder(_files.Keys);
    }
    public List<(string Path, PackFile File)> SearchFiles(string? textFilter, IReadOnlyList<string>? extensions) => PackFileListSearch.SearchFiles(_files, textFilter, extensions);
    public List<(string FileName, PackFile Pack)> FindAllWithExtention(string extention) => PackFileListSearch.FindAllWithExtention(_files, extention);

    public void Dispose()
    {
        if (_disposed)
            return;
        _files.Clear();
        _paths.Clear();
        _disposed = true;
    }
}
