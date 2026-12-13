using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework;

namespace Shared.Core.Settings
{
    /// <summary>Saves the vertex selection colour as { "X", "Y", "Z" }. A Vector3 only has fields, which the serializer
    /// skips, so versions up to 0.79 saved it as {}. That gives the default colour.</summary>
    internal class VertexSelectionColourJsonConverter : JsonConverter<Vector3>
    {
        public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var colour = document.RootElement;
            if (colour.ValueKind == JsonValueKind.Object
                && colour.TryGetProperty("X", out var x) && x.TryGetSingle(out var red)
                && colour.TryGetProperty("Y", out var y) && y.TryGetSingle(out var green)
                && colour.TryGetProperty("Z", out var z) && z.TryGetSingle(out var blue))
                return new Vector3(red, green, blue);

            return ApplicationSettings.DefaultVertexSelectionColour;
        }

        public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteNumber("X", value.X);
            writer.WriteNumber("Y", value.Y);
            writer.WriteNumber("Z", value.Z);
            writer.WriteEndObject();
        }
    }
}
