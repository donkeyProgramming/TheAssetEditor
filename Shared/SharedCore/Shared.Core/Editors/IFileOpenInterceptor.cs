using Shared.Core.PackFiles.Models;

namespace Shared.Core.Editors;

/// <summary>Allows a plugin to handle a file before the host selects an editor for its extension.</summary>
public interface IFileOpenInterceptor
{
    bool CanOpen(PackFile file, string fullPath);
    bool TryOpen(PackFile file, string fullPath);
}
