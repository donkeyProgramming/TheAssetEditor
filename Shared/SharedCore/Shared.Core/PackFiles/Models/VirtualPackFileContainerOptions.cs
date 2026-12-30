namespace Shared.Core.PackFiles.Models;

/// <summary>Initial files and presentation settings for a read-only in-memory pack-file container.</summary>
public sealed record VirtualPackFileContainerOptions(
    string Name,
    Shared.Core.Games.PackFileContainerType ContainerType,
    bool IsReadOnly,
    bool ShowInFileExplorer,
    IReadOnlyList<NewPackFileEntry> Files);
