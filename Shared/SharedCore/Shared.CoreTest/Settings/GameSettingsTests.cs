using System.Text.Json;
using Shared.Core.Games;
using Shared.Core.Settings;

namespace Shared.CoreTest.Settings
{
    internal class GameSettingsTests
    {
        [Test]
        public void Save_WritesTheGameByName()
        {
            var settings = new ApplicationSettingsService(GameTypeEnum.Warhammer3);

            var saved = JsonDocument.Parse(settings.ToJson()).RootElement;

            Assert.That(saved.GetProperty(nameof(ApplicationSettings.CurrentGame)).GetString(), Is.EqualTo(nameof(GameTypeEnum.Warhammer3)));
        }

        // Settings saved before games were written by name
        [Test]
        public void Load_GameSavedAsANumber_IsRead()
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJson($$"""{ "CurrentGame": {{(int)GameTypeEnum.Rome2}} }""");

            Assert.That(settings.CurrentSettings.CurrentGame, Is.EqualTo(GameTypeEnum.Rome2));
        }

        [TestCase("\"NotAGame\"")]
        [TestCase("\"RomeRemastered\"")]
        [TestCase("\"Unknown\"")]
        [TestCase("999")]
        public void Load_UnsupportedGame_ResetsToTheDefaults(string game)
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset($$"""{ "CurrentGame": {{game}}, "StartMaximised": true }""");

            Assert.That(settings.HasResetUnreadableSettings, Is.True);
            Assert.That(settings.CurrentSettings.CurrentGame, Is.EqualTo(new ApplicationSettings().CurrentGame));
            Assert.That(settings.CurrentSettings.StartMaximised, Is.False);
        }

        [Test]
        public void Load_GameFolderForAnUnsupportedGame_ResetsToTheDefaults()
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset("""{ "GameDirectories": [ { "Game": "RomeRemastered", "Path": "c:\\game" } ] }""");

            Assert.That(settings.HasResetUnreadableSettings, Is.True);
            Assert.That(settings.CurrentSettings.GameDirectories, Is.Empty);
        }

        [TestCase("not json")]
        [TestCase("null")]
        [TestCase("""{ "Theme": 999 }""")]
        public void Load_UnreadableSettings_ResetsToTheDefaults(string json)
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset(json);

            Assert.That(settings.HasResetUnreadableSettings, Is.True);
            Assert.That(settings.CurrentSettings.CurrentGame, Is.EqualTo(GameTypeEnum.Warhammer3));
        }

        [Test]
        public void Load_ValidSettings_AreNotReset()
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset("""{ "CurrentGame": "Rome2", "StartMaximised": true }""");

            Assert.That(settings.HasResetUnreadableSettings, Is.False);
            Assert.That(settings.CurrentSettings.CurrentGame, Is.EqualTo(GameTypeEnum.Rome2));
            Assert.That(settings.CurrentSettings.StartMaximised, Is.True);
        }
    }
}
