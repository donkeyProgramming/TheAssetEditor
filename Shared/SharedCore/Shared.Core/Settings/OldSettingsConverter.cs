using System.Text.Json;
using System.Text.Json.Nodes;
using Shared.Core.Games;

namespace Shared.Core.Settings
{
    /// <summary>Turns a settings file saved by an older version into the current format. 0.79 and earlier saved enums as
    /// numbers, and numbered the games differently, and 0.80 and 0.81 called pack editing direct pack editing. Settings
    /// already in the current format are left as they are.</summary>
    internal static class OldSettingsConverter
    {
        // The games by the numbers 0.79 gave them. Null is a game AssetEditor has no support for.
        private static readonly Game?[] s_games =
        [
            null, // Arena
            Game.Attila,
            null, // Empire
            null, // Napoleon
            null, // Rome Remastered
            Game.Rome2,
            null, // Shogun 2
            Game.ThreeKingdoms,
            Game.ThronesOfBritannia,
            Game.Warhammer,
            Game.Warhammer2,
            Game.Warhammer3,
            Game.Troy,
            Game.Pharaoh,
        ];

        private const int UnknownGame = -1;
        private const string SaveDefaults = "ModelSaveDefaultsPerGame";
        private const string KitbashPlugin = "kitbash";
        private const string DirectPackEditing = "EnableDirectPackEditing";

        /// <summary>Throws a <see cref="JsonException"/> if the text isn't JSON. A number that 0.79 never saved is left
        /// in place, for the caller to reject.</summary>
        public static string Convert(string json)
        {
            if (JsonNode.Parse(json) is not JsonObject settings)
                return json;

            // A game without support is dropped, so the default one is used
            if (ConvertGame(settings, nameof(ApplicationSettings.CurrentGame)) == false)
                settings.Remove(nameof(ApplicationSettings.CurrentGame));

            ConvertEnum<ThemeType>(settings, nameof(ApplicationSettings.Theme));
            ConvertEnum<BackgroundColour>(settings, nameof(ApplicationSettings.RenderEngineBackgroundColour));

            ConvertItems(settings[nameof(ApplicationSettings.GameDirectories)], x => ConvertGame(x, "Game"));
            ConvertItems(settings[nameof(ApplicationSettings.RecentPackFiles)], x =>
            {
                ConvertEnum<PackFileContainerType>(x, nameof(RecentPackFileInfo.ContainerType));
                return true;
            });

            MoveKitbashSaveDefaults(settings);
            RenameSetting(settings, DirectPackEditing, nameof(ApplicationSettings.EnablePackEditing));

            return settings.ToJsonString();
        }

        // Kitbash's save dialog choices were among the main settings before plugins had their own sections
        private static void MoveKitbashSaveDefaults(JsonObject settings)
        {
            if (settings[SaveDefaults] is not JsonArray saveDefaults)
                return;

            settings.Remove(SaveDefaults);
            ConvertItems(saveDefaults, x => ConvertGame(x, "Game"));

            if (settings[nameof(ApplicationSettings.Plugins)] is not JsonObject plugins)
                settings[nameof(ApplicationSettings.Plugins)] = plugins = [];
            if (plugins.ContainsKey(KitbashPlugin) == false)
                plugins[KitbashPlugin] = new JsonObject { [SaveDefaults] = saveDefaults };
        }

        private static void RenameSetting(JsonObject settings, string oldName, string newName)
        {
            if (settings.ContainsKey(oldName) == false)
                return;

            var value = settings[oldName];
            settings.Remove(oldName);
            if (settings.ContainsKey(newName) == false)
                settings[newName] = value;
        }

        private static void ConvertItems(JsonNode? list, Func<JsonObject, bool> convertOrDrop)
        {
            if (list is not JsonArray items)
                return;

            for (var i = items.Count - 1; i >= 0; i--)
            {
                if (items[i] is JsonObject item && convertOrDrop(item) == false)
                    items.RemoveAt(i);
            }
        }

        // False when it's a game 0.79 could save but that has no support
        private static bool ConvertGame(JsonObject owner, string property)
        {
            if (TryGetNumber(owner, property, out var number) == false)
                return true;
            if (number == UnknownGame)
                return false;
            if (number < 0 || number >= s_games.Length)
                return true;
            if (s_games[number] is not { } game)
                return false;

            owner[property] = game.ToString();
            return true;
        }

        // For the enums whose numbers haven't changed since 0.79
        private static void ConvertEnum<T>(JsonObject owner, string property) where T : struct, Enum
        {
            if (TryGetNumber(owner, property, out var number) && Enum.IsDefined(typeof(T), number))
                owner[property] = Enum.ToObject(typeof(T), number).ToString();
        }

        private static bool TryGetNumber(JsonObject owner, string property, out int number)
        {
            number = 0;
            return owner[property] is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out number);
        }
    }
}
