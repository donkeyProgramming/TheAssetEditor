using System.Collections.Generic;
using Editors.Audio.Shared.AudioProject.Models;

namespace Editors.Audio.Shared.Events
{
    public record AudioFilesChangedEvent(List<AudioFile> AudioFiles, bool AddToExistingAudioFiles, bool IsSetFromViewerItem, bool IsSetFromEditedViewerItem);
}
