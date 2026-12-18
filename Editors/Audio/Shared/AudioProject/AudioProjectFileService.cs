using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Editors.Audio.Shared.AudioProject.Models;
using Shared.Core.PackFiles.Models;

namespace Editors.Audio.Shared.AudioProject
{
    public interface IAudioProjectFileService
    {
        /// <summary>The project as it is written to its file, without its unused parts.</summary>
        byte[] SerialiseAudioProject(AudioProjectFile audioProject);
        AudioProjectFile DeserialiseAudioProject(PackFile packFile);
        /// <summary>For a project type that extends <see cref="AudioProjectFile"/>, such as a music project.</summary>
        T DeserialiseAudioProject<T>(PackFile packFile) where T : AudioProjectFile;
    }

    public class AudioProjectFileService : IAudioProjectFileService
    {
        public byte[] SerialiseAudioProject(AudioProjectFile audioProject)
        {
            var cleanedAudioProject = audioProject.Clean();

            var options = new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, WriteIndented = true };
            // By its runtime type, so a project type that extends AudioProjectFile keeps its own data.
            return JsonSerializer.SerializeToUtf8Bytes(cleanedAudioProject, cleanedAudioProject.GetType(), options);
        }

        public AudioProjectFile DeserialiseAudioProject(PackFile packFile) => DeserialiseAudioProject<AudioProjectFile>(packFile);

        public T DeserialiseAudioProject<T>(PackFile packFile) where T : AudioProjectFile
        {
            var bytes = packFile.DataSource.ReadData();
            var audioProjectJson = Encoding.UTF8.GetString(bytes);
            return JsonSerializer.Deserialize<T>(audioProjectJson);
        }
    }
}
