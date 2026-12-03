using System.Text.Json;

namespace Shared.Core.Settings
{
    /// <summary>Plugin settings that take over a field <see cref="ApplicationSettings"/> used to have. When the
    /// plugin's section doesn't exist yet, <see cref="Migrate"/> runs once on the new settings.</summary>
    public interface IMigratesRetiredSettings
    {
        void Migrate(RetiredSettingsFields retired);
    }

    /// <summary>Fields in ApplicationSettings.json that <see cref="ApplicationSettings"/> no longer has.</summary>
    public sealed class RetiredSettingsFields(IDictionary<string, JsonElement>? fields)
    {
        /// <summary>Reads a retired field and removes it, so the next save drops it.</summary>
        public bool TryTake<T>(string name, out T? value)
        {
            value = default;
            if (fields == null || fields.TryGetValue(name, out var json) == false)
                return false;

            try
            {
                value = json.Deserialize<T>();
            }
            catch (JsonException)
            {
                return false;
            }

            fields.Remove(name);
            return true;
        }
    }
}
