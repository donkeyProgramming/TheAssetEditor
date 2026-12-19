using System.Text.Json.Serialization;
using Shared.Core.Games;

namespace Shared.Core.PackFiles.Models
{
    public class PackFileSettings
    {
        [JsonPropertyOrder(-4)]
        public Game Game { get; set; } = Game.Unknown;

        /// <summary>The full path of the .pack that is written.</summary>
        [JsonPropertyOrder(-2)]
        public string? OutputPath { get; set; }

        [JsonPropertyOrder(-1)]
        public bool EnablePackFileCorruptionDetection { get; set; }
    }
}
