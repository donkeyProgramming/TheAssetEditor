#nullable disable
using System.Text.Json.Serialization;
using Editors.Audio.Shared.AudioProject.Models;

namespace Editors.MusicProjectEditor.MusicProject.Models
{
    /// <summary>
    /// A music project (.mproj): an audio project plus the music data in <see cref="Music"/>. The audio library
    /// knows only <see cref="AudioProjectFile"/>; loading and saving go through it with this type.
    /// </summary>
    public class MusicProjectFile : AudioProjectFile
    {
        // Written after the audio project's own data, where it was before music projects had their own type.
        [JsonPropertyOrder(1)]
        public MusicProjectData Music { get; set; } = new();

        public static MusicProjectFile From(AudioProjectFile audioProject, MusicProjectData music) => new()
        {
            Language = audioProject.Language,
            SoundBanks = audioProject.SoundBanks,
            StateGroups = audioProject.StateGroups,
            AudioFiles = audioProject.AudioFiles,
            Music = music,
        };

        public override MusicProjectFile Clean() => From(base.Clean(), Music?.Clean());
    }
}
