using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AssetEditor.Hosting.Plugins;

namespace E2EVerification
{
    public class PluginListServiceTests
    {
        static readonly Version s_current = new(0, 80, 0);

        string _root = null!;
        FakeWeb _web = null!;
        PluginInstaller _installer = null!;
        PluginListService _service = null!;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "AePluginList_" + Guid.NewGuid().ToString("N"));
            _web = new FakeWeb();
            _installer = new PluginInstaller(Path.Combine(_root, "Plugins"), Path.Combine(_root, "PluginChanges"));
            _service = new PluginListService(_installer, new HttpClient(_web), Path.Combine(_root, "Cache", "plugins.json"));
        }

        [TearDown]
        public void TearDown()
        {
            _web.Dispose();
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        internal sealed class FakeWeb : HttpMessageHandler
        {
            public Dictionary<string, byte[]> Files { get; } = [];
            public bool IsOffline { get; set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (IsOffline)
                    throw new HttpRequestException("Offline");
                return Task.FromResult(Files.TryGetValue(request.RequestUri!.ToString(), out var content)
                    ? new HttpResponseMessage { Content = new ByteArrayContent(content) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            /// <summary>Puts a plugin's zip online, and returns its entry for the list.</summary>
            public object AddRelease(string id, string version = "1.0.0", string builtFor = "0.80.0", params string[] dependsOn)
            {
                var zip = PluginInstallerTests.PluginZip(id, version).ToArray();
                var url = $"https://example.com/{id}-{version}.zip";
                Files[url] = zip;
                return new { version, assetEditorVersion = builtFor, dependsOn, published = "2027-01-15", downloadUrl = url, size = zip.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(zip)) };
            }

            public static object Plugin(string id, params object[] releases) =>
                new { id, name = id + " name", author = "Someone", description = "Does things", repo = "https://example.com/" + id, releases };

            public void SetList(params object[] plugins) =>
                Files[PluginListService.ListUrl] = JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, plugins });
        }

        async Task<IReadOnlyList<ListedPlugin>> GetList(params object[] plugins)
        {
            _web.SetList(plugins);
            return (await _service.GetListAsync()).Plugins;
        }

        string[] Pending() => _installer.GetPending().Select(x => $"{x.Id} {x.Install?.Version}").ToArray();

        [TestCase("0.80.0", "1.1.0", TestName = "The newest built for this version, not a newer one for an older AssetEditor")]
        [TestCase("0.81.0", "1.3.0", TestName = "The newest built for an older version if there's none for this one")]
        [TestCase("0.82.0", "1.4.0", TestName = "The only one built for this version")]
        [TestCase("0.78.0", null, TestName = "None if they're all built for a newer AssetEditor")]
        public async Task ChooseRelease(string assetEditorVersion, string? expected)
        {
            var list = await GetList(FakeWeb.Plugin("hello",
                _web.AddRelease("hello", "1.0.0", "0.80.0"), _web.AddRelease("hello", "1.1.0", "0.80"), _web.AddRelease("hello", "1.3.0", "0.79.0"), _web.AddRelease("hello", "1.4.0", "0.82.0")));
            Assert.That(list.Single().ChooseRelease(Version.Parse(assetEditorVersion))?.Version.ToString(), Is.EqualTo(expected));
        }

        [Test]
        public async Task Bad_entries_dont_hide_the_others()
        {
            var good = _web.AddRelease("hello");
            var list = await GetList(
                "text",
                FakeWeb.Plugin("../evil", good),
                FakeWeb.Plugin("no-releases"),
                FakeWeb.Plugin("bad-release", new { version = "x" }),
                FakeWeb.Plugin("http", new { version = "1.0", assetEditorVersion = "0.80", downloadUrl = "http://example.com/a.zip", size = 1, sha256 = new string('0', 64) }),
                new { id = "file-repo", name = "x", repo = "file:///c:/windows/system32/calc.exe", releases = new[] { good } },
                FakeWeb.Plugin("hello", good));
            Assert.That(list.Select(x => x.Id), Is.EqualTo(new[] { "hello" }));
        }

        object Revoked(string id, string reason) =>
            new { id, name = id + " name", repo = "https://example.com/" + id, releases = new[] { _web.AddRelease(id) }, revoked = reason };

        [Test]
        public async Task A_withdrawn_plugin_is_listed_without_releases_and_says_why()
        {
            var list = await GetList(
                Revoked("bad", "  Sends   your tokens\nsomewhere "),
                new { id = "partly", name = "Partly", repo = "https://example.com/partly", releases = new[] { _web.AddRelease("partly", "1.0.0"), _web.AddRelease("partly", "1.1.0") },
                    revokedVersions = new Dictionary<string, string> { ["1.1"] = "Breaks saves", ["not a version"] = "x" } });

            var bad = list.Single(x => x.Id == "bad");
            Assert.That(bad.Releases, Is.Empty);
            Assert.That(bad.RevokedReason("1.0.0"), Is.EqualTo("Sends your tokens somewhere"));
            Assert.That(bad.RevokedReason(null), Is.EqualTo("Sends your tokens somewhere"));

            var partly = list.Single(x => x.Id == "partly");
            Assert.That(partly.Revoked, Is.Null);
            Assert.That(partly.Releases.Select(x => x.Version.ToString()), Is.EqualTo(new[] { "1.0.0" }));
            Assert.That(partly.RevokedReason("1.1.0"), Is.EqualTo("Breaks saves"));
            Assert.That(partly.RevokedReason("1.0"), Is.Null);
            Assert.That(partly.RevokedReason("?"), Is.Null);
        }

        [Test]
        public async Task A_plugin_that_needs_a_withdrawn_one_isnt_installed()
        {
            var list = await GetList(Revoked("bad", "Malware"), FakeWeb.Plugin("needs-bad", _web.AddRelease("needs-bad", "1.0.0", "0.80.0", "bad")));

            Assert.That(() => PluginListService.FindDownloads(list.Single(x => x.Id == "needs-bad"), list, _ => false, s_current),
                Throws.TypeOf<PluginInstallException>().With.Message.Contains("withdrawn").And.Message.Contains("Malware"));
        }

        [Test]
        public async Task Startup_reads_the_withdrawn_plugins_from_the_list_saved_last_time()
        {
            await GetList(Revoked("bad", "Malware"), FakeWeb.Plugin("hello", _web.AddRelease("hello")));

            var saved = PluginRevocations.ReadSaved(Path.Combine(_root, "Cache", "plugins.json"));
            Assert.That(saved.ReasonFor("BAD", "1.0.0"), Is.EqualTo("Malware"));
            Assert.That(saved.ReasonFor("hello", "1.0.0"), Is.Null);
            Assert.That(PluginRevocations.ReadSaved(Path.Combine(_root, "missing.json")).ReasonFor("bad", "1.0.0"), Is.Null);
        }

        [TestCase("<html>", "isn't valid")]
        [TestCase("{}", "has no plugins")]
        [TestCase("""{ "schemaVersion": 2, "plugins": [] }""", "needs a newer AssetEditor")]
        public void Something_else_isnt_a_list(string json, string expected) =>
            Assert.That(() => PluginList.Parse(json), Throws.TypeOf<InvalidDataException>().With.Message.Contains(expected));

        [Test]
        public async Task Offline_it_gives_the_last_list_and_says_so()
        {
            _web.IsOffline = true;
            var result = await _service.GetListAsync();
            Assert.That(result.Plugins, Is.Empty);
            Assert.That(result.Error, Is.EqualTo("Offline"));
            Assert.That(result.SavedAt, Is.Null);

            _web.IsOffline = false;
            _web.SetList(FakeWeb.Plugin("hello", _web.AddRelease("hello")));
            result = await _service.GetListAsync();
            Assert.That(result.Plugins, Has.Count.EqualTo(1));
            Assert.That(result.Error, Is.Null);

            _web.IsOffline = true;
            result = await _service.GetListAsync();
            Assert.That(result.Plugins, Has.Count.EqualTo(1));
            Assert.That(result.Error, Is.EqualTo("Offline"));
            Assert.That(result.SavedAt, Is.Not.Null);
        }

        [Test]
        public async Task A_broken_list_doesnt_replace_the_last_good_one()
        {
            await GetList(FakeWeb.Plugin("hello", _web.AddRelease("hello")));
            _web.Files[PluginListService.ListUrl] = "<html>"u8.ToArray();
            var result = await _service.GetListAsync();
            Assert.That(result.Error, Is.Not.Null);
            Assert.That(result.Plugins, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task Installs_a_plugin_with_the_plugins_it_needs()
        {
            var list = await GetList(
                FakeWeb.Plugin("top", _web.AddRelease("top", dependsOn: ["Middle", "kitbash"])),
                FakeWeb.Plugin("middle", _web.AddRelease("middle", dependsOn: ["bottom", "top"])),
                FakeWeb.Plugin("bottom", _web.AddRelease("bottom")),
                FakeWeb.Plugin("unrelated", _web.AddRelease("unrelated")));

            var downloads = PluginListService.FindDownloads(list[0], list, x => x == "kitbash", s_current);
            Assert.That(downloads.Select(x => x.Plugin.Id), Is.EqualTo(new[] { "top", "middle", "bottom" }));

            await _service.InstallAsync(downloads);
            Assert.That(Pending(), Is.EqualTo(new[] { "bottom 1.0.0", "middle 1.0.0", "top 1.0.0" }));
        }

        [Test]
        public async Task A_plugin_whose_dependency_cant_be_installed_isnt_either()
        {
            var list = await GetList(
                FakeWeb.Plugin("a", _web.AddRelease("a", dependsOn: ["missing"])),
                FakeWeb.Plugin("b", _web.AddRelease("b", dependsOn: ["newer"])),
                FakeWeb.Plugin("newer", _web.AddRelease("newer", builtFor: "0.99.0")));
            Assert.That(() => PluginListService.FindDownloads(list[0], list, _ => false, s_current), Throws.TypeOf<PluginInstallException>().With.Message.Contains("'missing'"));
            Assert.That(() => PluginListService.FindDownloads(list[1], list, _ => false, s_current), Throws.TypeOf<PluginInstallException>().With.Message.Contains("newer name has no version"));
        }

        static IEnumerable<TestCaseData> BadDownloads()
        {
            yield return new TestCaseData(null, "404").SetArgDisplayNames("missing");
            yield return new TestCaseData(PluginInstallerTests.PluginZip("bottom", "6.6.6").ToArray(), "isn't the file that was listed").SetArgDisplayNames("replaced");
            yield return new TestCaseData(new byte[500_000], "isn't the file that was listed").SetArgDisplayNames("too long");
            yield return new TestCaseData(Array.Empty<byte>(), "isn't the file that was listed").SetArgDisplayNames("empty");
        }

        [TestCaseSource(nameof(BadDownloads))]
        public async Task If_one_download_is_bad_nothing_is_installed(byte[]? content, string expected)
        {
            var list = await GetList(FakeWeb.Plugin("top", _web.AddRelease("top", dependsOn: ["bottom"])), FakeWeb.Plugin("bottom", _web.AddRelease("bottom")));
            if (content == null)
                _web.Files.Remove("https://example.com/bottom-1.0.0.zip");
            else
                _web.Files["https://example.com/bottom-1.0.0.zip"] = content;

            var downloads = PluginListService.FindDownloads(list[0], list, _ => false, s_current);
            var error = Assert.ThrowsAsync<PluginInstallException>(() => _service.InstallAsync(downloads));
            Assert.That(error!.Message, Does.StartWith("bottom name: ").And.Contains(expected));
            Assert.That(Pending(), Is.Empty);
            Assert.That(Directory.GetDirectories(Path.Combine(_root, "PluginChanges", "Unpacked")), Is.Empty);
        }

        [Test]
        public async Task A_zip_with_another_plugin_in_it_is_refused()
        {
            var other = _web.AddRelease("other");
            var list = await GetList(FakeWeb.Plugin("hello", other));
            var downloads = PluginListService.FindDownloads(list[0], list, _ => false, s_current);
            var error = Assert.ThrowsAsync<PluginInstallException>(() => _service.InstallAsync(downloads));
            Assert.That(error!.Message, Does.Contain("has other 1.0.0 in it, not hello 1.0.0"));
            Assert.That(Pending(), Is.Empty);
        }
    }
}
