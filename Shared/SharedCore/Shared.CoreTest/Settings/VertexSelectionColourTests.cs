using Microsoft.Xna.Framework;
using Shared.Core.Settings;

namespace Shared.CoreTest.Settings
{
    internal class VertexSelectionColourTests
    {
        [Test]
        public void ColourIsTheSameAfterSavingAndLoading()
        {
            var saved = new ApplicationSettingsService();
            saved.CurrentSettings.VertexSelectionColour = new Vector3(0.25f, 0.5f, 0.75f);

            var loaded = new ApplicationSettingsService();
            loaded.LoadFromJson(saved.ToJson());

            Assert.That(loaded.CurrentSettings.VertexSelectionColour, Is.EqualTo(new Vector3(0.25f, 0.5f, 0.75f)));
        }

        // Versions up to 0.79 saved the colour without its values
        [Test]
        public void EmptySavedColour_GivesTheDefault()
        {
            var loaded = new ApplicationSettingsService();
            loaded.LoadFromJson("""{ "VertexSelectionColour": {} }""");

            Assert.That(loaded.CurrentSettings.VertexSelectionColour, Is.EqualTo(new ApplicationSettings().VertexSelectionColour));
        }
    }
}
