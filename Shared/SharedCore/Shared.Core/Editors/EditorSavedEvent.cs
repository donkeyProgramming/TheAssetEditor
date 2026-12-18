using Shared.Core.PackFiles.Models;

namespace Shared.Core.Editors
{
    public record EditorSavedEvent(IEditor Editor, IReadOnlyList<PackFile> OverwrittenFiles);
}
