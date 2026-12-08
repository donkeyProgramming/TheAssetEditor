using System.Text.Json;
using Shared.Core.Settings;

namespace Shared.CoreTest.Settings
{
    public class LegacyCameraSettingsTests
    {
        [TestCase(null)]
        [TestCase("\"BlenderStyle\"")]
        [TestCase("\"AssetEditorStyle\"")]
        [TestCase("0")]
        [TestCase("1")]
        [TestCase("null")]
        [TestCase("\"unrecognized-mode\"")]
        [TestCase("37")]
        [TestCase("{\"future\":true}")]
        public void LoadAndSavePreservesRetiredAndOtherSettings(string? legacyValue)
        {
            var camera = legacyValue == null ? "" : $",\"CameraControlMode\":{legacyValue}";
            var json = "{\"StartMaximised\":true,\"SelectedLangauge\":\"cn\",\"VisualEditorsGridSize\":28," +
                "\"Plugins\":{\"unavailable\":{\"Enabled\":false}},\"FutureSetting\":[1,{\"keep\":true}]" + camera + "}";
            var settings = new ApplicationSettingsService();
            settings.LoadFromJson(json);
            using var saved = JsonDocument.Parse(settings.ToJson());
            using var original = JsonDocument.Parse(json);

            Assert.Multiple(() =>
            {
                Assert.That(settings.CurrentSettings.StartMaximised, Is.True);
                Assert.That(settings.CurrentSettings.SelectedLangauge, Is.EqualTo("cn"));
                Assert.That(settings.CurrentSettings.VisualEditorsGridSize, Is.EqualTo(28));
                foreach (var property in original.RootElement.EnumerateObject())
                    Assert.That(JsonElement.DeepEquals(property.Value, saved.RootElement.GetProperty(property.Name)),
                        Is.True, property.Name);
                Assert.That(saved.RootElement.TryGetProperty("CameraControlMode", out _), Is.EqualTo(legacyValue != null));
            });

            settings.LoadFromJson(saved.RootElement.GetRawText());
            Assert.That(settings.CurrentSettings.SelectedLangauge, Is.EqualTo("cn"));
        }
    }
}
