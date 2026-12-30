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
            var settings = new ApplicationSettingsService(Game.Warhammer3);

            var saved = JsonDocument.Parse(settings.ToJson()).RootElement;

            Assert.That(saved.GetProperty(nameof(ApplicationSettings.ActiveGame)).GetString(), Is.EqualTo(nameof(Game.Warhammer3)));
        }

        [TestCase("\"NotAGame\"")]
        [TestCase("\"RomeRemastered\"")]
        [TestCase("\"Unknown\"")]
        [TestCase("999")]
        public void Load_UnsupportedGame_ResetsToTheDefaults(string game)
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset($$"""{ "ActiveGame": {{game}}, "StartMaximised": true }""");

            Assert.That(settings.HasResetUnreadableSettings, Is.True);
            Assert.That(settings.CurrentSettings.ActiveGame, Is.EqualTo(new ApplicationSettings().ActiveGame));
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
            Assert.That(settings.CurrentSettings.ActiveGame, Is.EqualTo(Game.Warhammer3));
        }

        [Test]
        public void Load_ValidSettings_AreNotReset()
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset("""{ "ActiveGame": "Rome2", "StartMaximised": true }""");

            Assert.That(settings.HasResetUnreadableSettings, Is.False);
            Assert.That(settings.CurrentSettings.ActiveGame, Is.EqualTo(Game.Rome2));
            Assert.That(settings.CurrentSettings.StartMaximised, Is.True);
        }

        [Test]
        public void Load_ActiveGameUnderItsOldName_IsKeptUnderTheNewOne()
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset("""{ "CurrentGame": "Rome2", "StartMaximised": true }""");

            Assert.That(settings.HasResetUnreadableSettings, Is.False);
            Assert.That(settings.CurrentSettings.ActiveGame, Is.EqualTo(Game.Rome2));
            Assert.That(settings.CurrentSettings.StartMaximised, Is.True);
            var saved = JsonDocument.Parse(settings.ToJson()).RootElement;
            Assert.That(saved.GetProperty("ActiveGame").GetString(), Is.EqualTo(nameof(Game.Rome2)));
            Assert.That(saved.TryGetProperty("CurrentGame", out _), Is.False);
        }

        // Editing packs is now chosen for each pack, so the old switch for it doesn't turn on Always edit packs directly
        [TestCase("EnableDirectPackEditing")]
        [TestCase("EnablePackEditing")]
        public void Load_OldPackEditingSwitch_LeavesAlwaysEditPacksDirectlyOff(string oldName)
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset($$"""{ "{{oldName}}": true, "StartMaximised": true }""");

            Assert.That(settings.HasResetUnreadableSettings, Is.False);
            Assert.That(settings.CurrentSettings.StartMaximised, Is.True);
            Assert.That(settings.CurrentSettings.AlwaysEditPacksDirectly, Is.False);
        }

        // As saved by 0.79, with the numbers of its own enums
        private const string SettingsFrom079 = """
            {
              "RecentPackFiles": [],
              "Theme": 1,
              "RenderEngineBackgroundColour": 2,
              "StartMaximised": true,
              "GameDirectories": [
                { "Game": 1, "Path": "c:\\attila" },
                { "Game": 4, "Path": "c:\\rome remastered" },
                { "Game": 5, "Path": null },
                { "Game": 7, "Path": "c:\\3k" },
                { "Game": 9, "Path": "c:\\wh1" },
                { "Game": 10, "Path": "c:\\wh2" },
                { "Game": 11, "Path": "c:\\wh3" },
                { "Game": 12, "Path": "c:\\troy" },
                { "Game": 13, "Path": "c:\\pharaoh" }
              ],
              "CurrentGame": 10,
              "IsFirstTimeStartingApplication": false,
              "VertexSelectionColour": {},
              "SelectedLangauge": "cn",
              "CameraControlMode": 1,
              "ModelSaveDefaultsPerGame": [
                { "Game": 11, "GeometryStrategy": "Rmv8", "MaterialStrategy": "WsModel_Warhammer3", "LodStrategy": "AssetEditor", "OnlySaveVisible": true }
              ]
            }
            """;

        [Test]
        public void Load_SettingsFrom079_AreKept()
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset(SettingsFrom079);

            var current = settings.CurrentSettings;
            Assert.Multiple(() =>
            {
                Assert.That(settings.HasResetUnreadableSettings, Is.False);
                Assert.That(current.ActiveGame, Is.EqualTo(Game.Warhammer2));
                Assert.That(current.Theme, Is.EqualTo(ThemeType.LightTheme));
                Assert.That(current.RenderEngineBackgroundColour, Is.EqualTo(BackgroundColour.Green));
                Assert.That(current.StartMaximised, Is.True);
                Assert.That(current.IsFirstTimeStartingApplication, Is.False);
                Assert.That(current.SelectedLangauge, Is.EqualTo("cn"));
                // Rome Remastered isn't supported, so its folder is dropped
                Assert.That(current.GameDirectories, Is.EqualTo(new ApplicationSettings.GamePathPair[]
                {
                    new(Game.Attila, "c:\\attila"),
                    new(Game.Rome2, null!),
                    new(Game.ThreeKingdoms, "c:\\3k"),
                    new(Game.Warhammer, "c:\\wh1"),
                    new(Game.Warhammer2, "c:\\wh2"),
                    new(Game.Warhammer3, "c:\\wh3"),
                    new(Game.Troy, "c:\\troy"),
                    new(Game.Pharaoh, "c:\\pharaoh"),
                }));
            });
        }

        [Test]
        public void Load_SettingsFrom079_MovesKitbashSaveDefaultsToItsSection()
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset(SettingsFrom079);

            var saved = JsonDocument.Parse(settings.ToJson()).RootElement;
            var defaults = saved.GetProperty("Plugins").GetProperty("kitbash").GetProperty("ModelSaveDefaultsPerGame");
            Assert.That(defaults.GetArrayLength(), Is.EqualTo(1));
            Assert.That(defaults[0].GetProperty("Game").GetString(), Is.EqualTo(nameof(Game.Warhammer3)));
            Assert.That(saved.TryGetProperty("ModelSaveDefaultsPerGame", out _), Is.False);
        }

        [TestCase(0, PackFileContainerType.Database)]
        [TestCase(1, PackFileContainerType.Normal)]
        [TestCase(2, PackFileContainerType.SystemFolder)]
        public void Load_RecentPackFrom079_IsKept(int savedType, PackFileContainerType expected)
        {
            var existingPath = JsonSerializer.Serialize(Path.GetTempPath());
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset($$"""{ "RecentPackFiles": [ { "Path": {{existingPath}}, "ContainerType": {{savedType}}, "IsReadOnly": true } ] }""");

            Assert.That(settings.CurrentSettings.RecentPackFiles, Is.EqualTo(new[] { new RecentPackFileInfo(Path.GetTempPath(), expected, true) }));
        }

        [TestCase(-1)]
        [TestCase(0)]
        public void Load_UnsupportedGameFrom079_UsesTheDefaultGameAndKeepsTheRest(int savedGame)
        {
            var settings = new ApplicationSettingsService();

            settings.LoadFromJsonOrReset($$"""{ "CurrentGame": {{savedGame}}, "StartMaximised": true }""");

            Assert.That(settings.HasResetUnreadableSettings, Is.False);
            Assert.That(settings.CurrentSettings.ActiveGame, Is.EqualTo(new ApplicationSettings().ActiveGame));
            Assert.That(settings.CurrentSettings.StartMaximised, Is.True);
        }

        [Test]
        public void ResetToDefaults_ResetsTheSettingsAndGameFolders_KeepsLanguagePluginsAndRecentPacks()
        {
            var settings = new ApplicationSettingsService();
            var current = settings.CurrentSettings;
            current.Theme = ThemeType.LightTheme;
            current.CameraZoomSpeed = 3;
            current.KeepLogsForDays = 0;
            current.GameDirectories.Add(new ApplicationSettings.GamePathPair(Game.Warhammer3, @"C:\Games\WH3\data"));
            current.SelectedLangauge = "cn";
            current.GameLanguage = GameLanguage.French;
            current.DisabledPlugins.Add("some.plugin");
            current.IsFirstTimeStartingApplication = false;
            settings.AddRecentlyOpenedPackFile("a.pack", PackFileContainerType.Normal, false);

            settings.ResetToDefaults();

            var defaults = new ApplicationSettings();
            Assert.Multiple(() =>
            {
                Assert.That(settings.CurrentSettings, Is.SameAs(current));
                Assert.That(current.Theme, Is.EqualTo(defaults.Theme));
                Assert.That(current.CameraZoomSpeed, Is.EqualTo(defaults.CameraZoomSpeed));
                Assert.That(current.KeepLogsForDays, Is.EqualTo(defaults.KeepLogsForDays));
                Assert.That(current.GameDirectories, Is.Empty);
                Assert.That(current.SelectedLangauge, Is.EqualTo("cn"));
                Assert.That(current.DisabledPlugins, Is.EqualTo(new[] { "some.plugin" }));
                Assert.That(current.GameLanguage, Is.EqualTo(GameLanguage.SameAsGame));
                Assert.That(current.IsFirstTimeStartingApplication, Is.False);
                Assert.That(current.RecentPackFiles.Select(x => x.Path), Is.EqualTo(new[] { "a.pack" }));
            });
        }

        [Test]
        public void RecentPacks_KeepTheNewestUpToTheMaximum()
        {
            var settings = new ApplicationSettingsService();
            settings.CurrentSettings.MaxRecentPackFiles = 2;

            foreach (var name in new[] { "a", "b", "c" })
                settings.AddRecentlyOpenedPackFile(name, PackFileContainerType.Normal, false);

            Assert.That(settings.CurrentSettings.RecentPackFiles.Select(x => x.Path), Is.EqualTo(new[] { "b", "c" }));
        }

        [TestCase(1, new[] { "c" })]
        [TestCase(0, new string[0])]
        [TestCase(-3, new string[0])]
        public void LoweringTheMaximum_DropsTheOldestOnTrim(int max, string[] expected)
        {
            var settings = new ApplicationSettingsService();
            foreach (var name in new[] { "a", "b", "c" })
                settings.AddRecentlyOpenedPackFile(name, PackFileContainerType.Normal, false);

            settings.CurrentSettings.MaxRecentPackFiles = max;
            settings.TrimRecentPackFiles();

            Assert.That(settings.CurrentSettings.RecentPackFiles.Select(x => x.Path), Is.EqualTo(expected));
        }

        [Test]
        public void RecentProject_ReplacesItsEarlierEntries_ButNotAnotherProjects()
        {
            var folder = Directory.CreateTempSubdirectory("RecentProject_").FullName;
            try
            {
                var otherPath = Path.Combine(folder, "other.aeproj");
                File.WriteAllText(otherPath, "{}");
                var settings = new ApplicationSettingsService(Game.Warhammer3);
                string[] paths = [folder, Path.Combine(folder, "old_name.aeproj"), otherPath, Path.Combine(folder, "my_mod.aeproj")];
                foreach (var path in paths)
                    settings.AddRecentlyOpenedPackFile(path, PackFileContainerType.SystemFolder, false);

                Assert.That(settings.CurrentSettings.RecentPackFiles.Select(x => x.Path), Is.EqualTo(new[] { otherPath, paths[^1] }));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestCase("renamed.aeproj", true)]
        [TestCase("deleted_project", false)]
        public void Load_RecentProjectThatIsGone_IsKeptOnlyWhenItsFileMayHaveBeenRenamed(string name, bool isKept)
        {
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + name);
            var settings = new ApplicationSettingsService(Game.Warhammer3);

            settings.LoadFromJsonOrReset($$"""{ "RecentPackFiles": [ { "Path": {{JsonSerializer.Serialize(path)}}, "ContainerType": "SystemFolder", "IsReadOnly": false } ] }""");

            Assert.That(settings.CurrentSettings.RecentPackFiles, Has.Count.EqualTo(isKept ? 1 : 0));
        }
    }
}
