using System.Collections.Generic;

namespace Editors.Audio.Shared.Events
{
    public record AudioFilesExplorerNodeSelectedEvent(List<string> WavFilePaths);
}
