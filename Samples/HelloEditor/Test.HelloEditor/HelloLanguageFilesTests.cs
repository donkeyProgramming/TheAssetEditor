using System.Text.Json;
using System.Text.RegularExpressions;
using Editors.HelloEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.HelloEditor
{
    // The E2E language tests only cover the plugins built into the app, so a plugin outside that list checks its own
    // strings
    public class HelloLanguageFilesTests
    {
        // The files the sample has. It has no French: a plugin may leave a language out, and French then shows English
        static readonly string[] Languages = ["En", "Cn"];

        static Dictionary<string, string> Read(string language)
        {
            using var stream = new LanguageResources("hello", typeof(HelloPlugin).Assembly).Open(language);
            Assert.That(stream, Is.Not.Null, $"Language_{language}.json is not embedded");
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream!)!;
        }

        // A translation may leave keys out, as they fall back to English, but can't have one English doesn't
        [Test]
        public void Every_translated_key_is_an_english_key()
        {
            var english = Read("En").Keys;
            foreach (var language in Languages)
                Assert.That(Read(language).Keys.Except(english), Is.Empty, language);
        }

        // The editor names, the Tools section, the menu and its items, and every {loc:Loc} in the XAML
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
                ToolsMenuSection.LanguageKey(HelloPlugin.ToolsSection),
                MainMenu.LanguageKey(HelloPlugin.Menu),
                "Hello.Greeting.Title",
                HelloPlugin.NewFileLanguageKey,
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
