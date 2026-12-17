using System.Text.Json;
using System.Text.RegularExpressions;
using Editors.HelloEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Services;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.HelloEditor
{
    // The E2E language tests only cover the plugins built into the app, so a plugin outside that list checks its own
    // strings
    public class HelloLanguageFilesTests
    {
        static readonly string[] Languages = ["En", "Cn", "Fr"];

        static Dictionary<string, string> Read(string language)
        {
            using var stream = new LanguageResources("hello", typeof(HelloPlugin).Assembly).Open(language);
            Assert.That(stream, Is.Not.Null, $"Language_{language}.json is not embedded");
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream!)!;
        }

        [Test]
        public void Every_language_has_the_same_keys()
        {
            var english = Read("En").Keys;
            foreach (var language in Languages)
                Assert.That(Read(language).Keys, Is.EquivalentTo(english), language);
        }

        // The editor names, the Editors menu section, the menu and its items, and every {loc:Loc} in the XAML
        [TestCase("en")]
        [TestCase("cn")]
        [TestCase("fr")]
        public void Every_key_the_plugin_uses_resolves(string language)
        {
            using var runner = new AssetEditorTestRunner([new HelloPlugin()]);
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage(language);

            var keys = new List<string>
            {
                EditorNames.LanguageKey(HelloPlugin.HelloTextEditor),
                EditorNames.LanguageKey(HelloPlugin.HelloSceneEditor),
                EditorNames.NewFileLanguageKey(HelloPlugin.HelloTextEditor),
                EditorsMenuSection.LanguageKey(HelloPlugin.EditorsSection),
                MainMenu.LanguageKey(HelloPlugin.Menu),
                "Hello.Greeting.Title",
                HelloPlugin.NewFileLanguageKey,
                "MenuBar.Edit.Hello.InsertGreeting",
                "MenuBar.Edit.Hello.InsertGreeting.ToolTip",
            };
            keys.AddRange(runner.ServiceProvider.GetRequiredService<MainMenuRegistry>().Get(HelloPlugin.Menu).Select(x => x.LanguageKey));
            keys.AddRange(XamlKeys());

            Assert.That(keys.Where(key => localization.Get(key) == key), Is.Empty);
        }

        static IEnumerable<string> XamlKeys()
        {
            var root = Directory.GetParent(PathHelper.GetDataFolder("AssetEditor"))!.FullName;
            var folder = Path.Combine(root, "Samples", "HelloEditor", "Editors.HelloEditor");
            var xamlKey = new Regex(@"\{(?:\w+:)?Loc(?:Extension)?\s+(?:Key=)?([^},\s]+)");

            var keys = Directory.EnumerateFiles(folder, "*.xaml", SearchOption.AllDirectories)
                .SelectMany(file => xamlKey.Matches(File.ReadAllText(file)).Select(x => x.Groups[1].Value))
                .ToList();
            Assert.That(keys, Is.Not.Empty);
            return keys;
        }
    }
}
