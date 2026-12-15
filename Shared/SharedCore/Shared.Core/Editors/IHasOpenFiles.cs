using Shared.Core.PackFiles.Models;

namespace Shared.Core.Editors
{
    /// <summary>An editor with files from the packs open. AE closes it with their pack, after asking, and gives it their
    /// new version when they are changed by something else. Implement <see cref="IFileEditor"/> for an editor of one file,
    /// and <see cref="IMultiFileEditor"/> for one that has several open, or whose file is only a part of what it shows.</summary>
    public interface IHasOpenFiles : IEditor
    {
        IEnumerable<PackFile> OpenFiles { get; }
    }
}
