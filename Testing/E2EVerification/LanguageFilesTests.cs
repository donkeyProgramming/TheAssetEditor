using System.Text.Json;
using System.Text.RegularExpressions;
using AssetEditor.Services;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Services;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace E2EVerification
{
    // The host keeps its strings in Language_<code>.json beside the exe, and each plugin embeds its own.
    // Tools/split_language_files.py decides which keys go where.
    public class LanguageFilesTests
    {
        static readonly string[] Languages = ["En", "Cn", "Fr"];

        // Each owner's strings: the host's files, then each built-in plugin's embedded ones
        static IEnumerable<(string Owner, Func<string, Dictionary<string, string>?> Read)> Owners()
        {
            yield return ("AssetEditor", language =>
            {
                var path = Path.Combine(AppContext.BaseDirectory, $"Language_{language}.json");
                return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) : null;
            });

            foreach (var plugin in BuiltInPlugins.Load())
            {
                var resources = new LanguageResources(plugin.Info.Id, plugin.GetType().Assembly);
                yield return (plugin.Info.Id, language =>
                {
                    using var stream = resources.Open(language);
                    return stream == null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                });

                // A plugin can also register strings for projects it pulls in, such as the Kitbash UV editor
                var services = new ServiceCollection();
                plugin.ConfigureServices(services);
                foreach (var extra in services.Where(x => x.ServiceType == typeof(LanguageResources)).Select(x => x.ImplementationInstance).OfType<LanguageResources>())
                {
                    yield return (extra.Owner, language =>
                    {
                        using var stream = extra.Open(language);
                        return stream == null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                    });
                }
            }
        }

        static IEnumerable<string> OwnerNames() => Owners().Select(x => x.Owner);

        // A translation may leave keys out, or be missing altogether, since LocalizationManager falls back to English,
        // but can't have a key English doesn't, which would be a typo or a key left behind after a rename
        [TestCaseSource(nameof(OwnerNames))]
        public void Every_translated_key_is_an_english_key(string owner)
        {
            var read = Owners().Single(x => x.Owner == owner).Read;
            var english = read("En");
            foreach (var language in Languages.Skip(1))
            {
                var other = read(language);
                if (english == null)
                {
                    Assert.That(other, Is.Null, $"{owner} has a {language} language file but no English one");
                    continue;
                }

                Assert.That((other ?? []).Keys.Except(english.Keys), Is.Empty, $"keys in {owner}'s {language} file but not its English one");
            }
        }

        [Test]
        public void No_key_is_defined_by_two_owners()
        {
            var owners = Owners()
                .SelectMany(x => (x.Read("En") ?? []).Keys.Select(key => (Key: key, x.Owner)))
                .GroupBy(x => x.Key)
                .Where(x => x.Count() > 1)
                .Select(x => $"{x.Key}: {string.Join(", ", x.Select(y => y.Owner))}")
                .ToList();
            Assert.That(owners, Is.Empty);
        }

        [Test]
        public void The_plugins_have_strings_of_their_own()
        {
            var withStrings = Owners().Skip(1).Count(x => x.Read("En") != null);
            Assert.That(withStrings, Is.GreaterThan(10));
        }

        // LocalizationManager merges the host's strings with every plugin's, in each language
        [TestCase("en")]
        [TestCase("cn")]
        [TestCase("fr")]
        public void Every_key_resolves_once_merged(string language)
        {
            using var runner = new AppTestRunner();
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage(language);

            var keys = Owners().SelectMany(x => (x.Read("En") ?? []).Keys).ToList();
            Assert.That(keys.Where(key => localization.Get(key) == key), Is.Empty);
        }

        // Every {loc:Loc Key} in the XAML, and every Get("A.Key") in the C#, names a key some owner defines
        [Test]
        public void Every_key_the_source_names_exists()
        {
            var root = Directory.GetParent(PathHelper.GetDataFolder("AssetEditor"))!.FullName;
            var keys = Owners().SelectMany(x => (x.Read("En") ?? []).Keys).ToHashSet();
            var xamlKey = new Regex(@"\{(?:\w+:)?Loc(?:Extension)?\s+(?:Key=)?([^},\s]+)");
            var codeKey = new Regex(@"\.Get\(\s*""([A-Za-z_]\w*(?:\.\w+)+)""\s*\)");

            var missing = new List<string>();
            foreach (var folder in new[] { "AssetEditor", "Editors", "Shared", "GameWorld" })
            {
                foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.*", SearchOption.AllDirectories))
                {
                    var pattern = Path.GetExtension(file) switch { ".xaml" => xamlKey, ".cs" => codeKey, _ => null };
                    if (pattern == null || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                        continue;
                    foreach (Match match in pattern.Matches(File.ReadAllText(file)))
                    {
                        if (keys.Contains(match.Groups[1].Value) == false)
                            missing.Add($"{Path.GetRelativePath(root, file)}: {match.Groups[1].Value}");
                    }
                }
            }

            Assert.That(missing, Is.Empty);
        }
    }
}
