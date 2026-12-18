using Shared.Core.Services;

namespace Shared.Core.PackFiles.Models
{
    public record RemovedItem(string Path, IReadOnlyDictionary<string, PackFile> Files, RecycledItem? RecycledItem = null)
    {
        public bool IsFolder => !Files.ContainsKey(Path);
    }
}
