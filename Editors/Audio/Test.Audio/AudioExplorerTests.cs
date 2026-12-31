using Editors.Audio.AudioExplorer;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Editors.Audio.Shared.Storage;
using Editors.Audio.Shared.Wwise;
using Editors.Audio.Shared.Wwise.HircExploration;
using Editors.Audio.WaveformVisualiser.Presentation;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.GameFormats.Wwise.Enums;
using Shared.GameFormats.Wwise.Hirc;
using Shared.GameFormats.Wwise.Hirc.V136;
using Shared.GameFormats.Wwise.Hirc.V136.Shared;

namespace Test.Audio
{
    [TestFixture]
    internal class AudioExplorerTests
    {
        [Test]
        public void AutoExpandNode_ExpandsFirstStatePathAndCompleteAudioSubtree()
        {
            var sourceActor = new HircTreeNode { DisplayName = "State [VO_Actor] - source", IsMetaNode = true };
            var firstCulture = new HircTreeNode { DisplayName = "State [VO_Culture] - first culture", IsMetaNode = true };
            var otherCulture = new HircTreeNode { DisplayName = "State [VO_Culture] - other culture", IsMetaNode = true };
            var firstTargetActor = new HircTreeNode { DisplayName = "State [VO_Actor] - first target", IsMetaNode = true };
            var otherTargetActor = new HircTreeNode { DisplayName = "State [VO_Actor] - other target", IsMetaNode = true };

            var soundBesideContainer = new HircTreeNode { DisplayName = "Sound 1" };
            var randomContainer = new HircTreeNode { DisplayName = "Random Container" };
            var soundInContainer = new HircTreeNode { DisplayName = "Sound 2" };
            var nestedContainer = new HircTreeNode { DisplayName = "Nested Random Container" };
            var nestedSound = new HircTreeNode { DisplayName = "Sound 3" };

            sourceActor.Children.Add(firstCulture);
            sourceActor.Children.Add(otherCulture);
            firstCulture.Children.Add(firstTargetActor);
            firstCulture.Children.Add(otherTargetActor);
            firstTargetActor.Children.Add(soundBesideContainer);
            firstTargetActor.Children.Add(randomContainer);
            randomContainer.Children.Add(soundInContainer);
            randomContainer.Children.Add(nestedContainer);
            nestedContainer.Children.Add(nestedSound);

            AudioExplorerViewModel.AutoExpandNode(sourceActor);

            Assert.Multiple(() =>
            {
                Assert.That(sourceActor.IsExpanded, Is.True);
                Assert.That(firstCulture.IsExpanded, Is.True);
                Assert.That(firstTargetActor.IsExpanded, Is.True);
                Assert.That(soundBesideContainer.IsExpanded, Is.True);
                Assert.That(randomContainer.IsExpanded, Is.True);
                Assert.That(soundInContainer.IsExpanded, Is.True);
                Assert.That(nestedContainer.IsExpanded, Is.True);
                Assert.That(nestedSound.IsExpanded, Is.True);
                Assert.That(otherCulture.IsExpanded, Is.False);
                Assert.That(otherTargetActor.IsExpanded, Is.False);
            });
        }

        // An event has the same ID in every language, so it is only the bank that tells them apart
        [Test]
        public void SelectingAnEventAlreadyShown_ShowsItFromTheOtherLanguagesBank()
        {
            var english = CreateEvent("english(uk)");
            var french = CreateEvent("french(france)");
            var viewModel = CreateViewModel(CreateRepository(english, french));
            viewModel.SearchByActionEvent = true;
            var explorerList = viewModel.ExplorerFilter.ExplorerList;

            explorerList.SelectedItem = explorerList.Values.Single(x => x.HircItem == english);
            viewModel.SelectedNode = viewModel.TreeList.Single();
            explorerList.SelectedItem = explorerList.Values.Single(x => x.HircItem == french);

            Assert.That(viewModel.TreeList.Single().Hirc, Is.SameAs(french));
        }

        [Test]
        public void LoadingLanguages_ListsTheirEvents()
        {
            var viewModel = CreateViewModel(CreateRepository(CreateEvent("english(uk)")));
            viewModel.SearchByActionEvent = true;

            viewModel.LoadAudioRepositoryForSelectedLanguagesCommand.Execute(null);

            Assert.That(viewModel.ExplorerFilter.ExplorerList.Values, Has.Count.EqualTo(1));
        }

        [Test]
        public void Languages_StartWithOnlyTheGamesTicked()
        {
            var gameDataFolder = Directory.CreateTempSubdirectory("AudioExplorerTests_").FullName;
            File.WriteAllText(Path.Combine(gameDataFolder, "audio_fr.pack"), "");
            var settings = new ApplicationSettingsService(Game.Warhammer3);
            settings.CurrentSettings.GameLanguage = GameLanguage.French;
            settings.CurrentSettings.GameDirectories.RemoveAll(x => x.Game == Game.Warhammer3);
            settings.CurrentSettings.GameDirectories.Add(new ApplicationSettings.GamePathPair(Game.Warhammer3, gameDataFolder));
            var repository = CreateRepository();

            var viewModel = CreateViewModel(repository, settings);
            Directory.Delete(gameDataFolder, true);

            Assert.That(viewModel.SelectedLanguages, Is.EqualTo(new[] { Wh3Language.FrenchFrance }));
            repository.Verify(x => x.Load(new List<string> { "french(france)" }), Times.Once);
        }

        [Test]
        public void EventNames_IncludeTheBanksLanguageUnlessItIsForEveryLanguage()
        {
            var global = new CAkEvent_V136 { Id = 1, HircType = AkBkHircType.Event, BnkFilePath = @"audio\wwise\global.bnk" };
            var viewModel = CreateViewModel(CreateRepository(CreateEvent("french(france)"), CreateEvent("english(uk)"), global));

            viewModel.SearchByActionEvent = true;

            Assert.That(viewModel.ExplorerFilter.ExplorerList.Values.Select(x => x.DisplayName), Is.EquivalentTo(new[]
            {
                @"Play_Sound (english(uk)\battle.bnk)",
                @"Play_Sound (french(france)\battle.bnk)",
                "Play_Sound (global.bnk)"
            }));
        }

        [Test]
        public void SearchingByVOActorOrId_ShowsTheLanguage()
        {
            var french = CreateDialogueEvent("french(france)");
            var english = CreateDialogueEvent("english(uk)");
            var repository = CreateRepository();
            repository.Setup(x => x.GetHircs(AkBkHircType.Dialogue_Event)).Returns([english, french]);
            repository.Setup(x => x.HircsById).Returns(new Dictionary<uint, List<HircItem>> { [1] = [english, french] });
            repository.Setup(x => x.StatesByStateGroup).Returns(new Dictionary<string, List<string>> { ["VO_Actor"] = ["Play_Sound"] });
            var viewModel = CreateViewModel(repository);
            var explorerList = viewModel.ExplorerFilter.ExplorerList;

            viewModel.SearchByVOActor = true;
            explorerList.SelectedItem = explorerList.Values.Single();
            Assert.That(viewModel.TreeList.Select(x => x.DisplayName), Is.EqualTo(new[]
            {
                @"Dialogue Event - Play_Sound (english(uk)\battle.bnk)",
                @"Dialogue Event - Play_Sound (french(france)\battle.bnk)"
            }));

            viewModel.SearchByHircId = true;
            Assert.That(explorerList.Values.Select(x => x.DisplayName), Is.EquivalentTo(new[] { @"1 (english(uk)\battle.bnk)", @"1 (french(france)\battle.bnk)" }));
        }

        private static CAkDialogueEvent_V136 CreateDialogueEvent(string language)
        {
            return new CAkDialogueEvent_V136 { Id = 1, HircType = AkBkHircType.Dialogue_Event, BnkFilePath = $@"audio\wwise\{language}\battle.bnk" };
        }

        private static AudioExplorerViewModel CreateViewModel(Mock<IAudioRepository> repository) => CreateViewModel(repository, new ApplicationSettingsService(Game.Warhammer3));

        private static AudioExplorerViewModel CreateViewModel(Mock<IAudioRepository> repository, ApplicationSettingsService settings)
        {
            var waveformVisualiser = new WaveformVisualiserViewModel(
                new Mock<IEventHub>().Object,
                new LocalizationManager(),
                new Mock<ISoundEngine>().Object,
                new Mock<IWaveformRendererService>().Object,
                new Mock<IWaveformVisualisationCacheService>().Object);
            return new AudioExplorerViewModel(settings, repository.Object, waveformVisualiser);
        }

        private static Mock<IAudioRepository> CreateRepository(params HircItem[] events)
        {
            var repository = new Mock<IAudioRepository>();
            repository.Setup(x => x.GetHircs(AkBkHircType.Dialogue_Event)).Returns([]);
            repository.Setup(x => x.GetHircs(AkBkHircType.Event)).Returns([.. events]);
            repository.Setup(x => x.GetNameFromId(It.IsAny<uint>())).Returns("Play_Sound");
            return repository;
        }

        private static CAkEvent_V136 CreateEvent(string language)
        {
            return new CAkEvent_V136 { Id = 1, HircType = AkBkHircType.Event, BnkFilePath = $@"audio\wwise\{language}\battle.bnk" };
        }

        [Test]
        public void ParentParser_ResolvesParentUsingReferringBnkPath()
        {
            const string BnkPath = @"audio\wwise\test.bnk";
            const uint ParentId = 2;
            var sound = new CAkSound_V136
            {
                Id = 1,
                HircType = AkBkHircType.Sound,
                BnkFilePath = BnkPath,
                NodeBaseParams = new NodeBaseParams_V136 { DirectParentId = ParentId }
            };
            var parent = new CAkActorMixer_V136
            {
                Id = ParentId,
                HircType = AkBkHircType.ActorMixer,
                BnkFilePath = BnkPath,
                NodeBaseParams = new NodeBaseParams_V136 { DirectParentId = 0 }
            };
            var repository = new Mock<IAudioRepository>();
            repository
                .Setup(x => x.ResolveHircReferences(It.IsAny<IReadOnlyCollection<HircReferenceRequest>>()))
                .Returns((IReadOnlyCollection<HircReferenceRequest> requests) =>
                {
                    var request = requests.Single();
                    return new Dictionary<HircReferenceRequest, Shared.GameFormats.Wwise.Hirc.HircItem> { [request] = parent };
                });

            var nodes = new HircTreeParentParser(repository.Object).BuildHierarchyAsFlatList(sound);

            repository.Verify(
                x => x.ResolveHircReferences(
                    It.Is<IReadOnlyCollection<HircReferenceRequest>>(
                        requests => requests.Contains(new HircReferenceRequest(ParentId, BnkPath)))),
                Times.Once);
            Assert.That(nodes.Select(node => node.Hirc), Does.Contain(parent));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChildrenParser_ResolvesSiblingReferencesInOneBankAwareBatch(bool lazyLoadChildren)
        {
            const string BnkPath = @"audio\wwise\test.bnk";
            var root = new CAkActorMixer_V136
            {
                Id = 1,
                HircType = AkBkHircType.ActorMixer,
                BnkFilePath = BnkPath,
                Children = new Children_V136 { ChildIds = [2, 3] }
            };
            var firstChild = new CAkActorMixer_V136 { Id = 2, HircType = AkBkHircType.ActorMixer, BnkFilePath = BnkPath };
            var secondChild = new CAkActorMixer_V136 { Id = 3, HircType = AkBkHircType.ActorMixer, BnkFilePath = BnkPath };
            var repository = new Mock<IAudioRepository>();
            repository
                .Setup(x => x.ResolveHircReferences(It.IsAny<IReadOnlyCollection<HircReferenceRequest>>()))
                .Returns((IReadOnlyCollection<HircReferenceRequest> requests) => requests.ToDictionary(
                    request => request,
                    request => request.HircId == firstChild.Id
                        ? (Shared.GameFormats.Wwise.Hirc.HircItem)firstChild
                        : secondChild));

            var tree = new HircTreeChildrenParser(repository.Object, lazyLoadChildren).BuildHierarchy(root);
            if (lazyLoadChildren)
                tree.IsExpanded = true;

            repository.Verify(
                x => x.ResolveHircReferences(
                    It.Is<IReadOnlyCollection<HircReferenceRequest>>(
                        requests => requests.Count == 2 &&
                                    requests.Contains(new HircReferenceRequest(2, BnkPath)) &&
                                    requests.Contains(new HircReferenceRequest(3, BnkPath)))),
                Times.Once);
            Assert.That(tree.Children.Select(node => node.Hirc), Is.EquivalentTo(new[] { firstChild, secondChild }));
        }

        [Test]
        public void ConvertWemToWav_DecodesAnEncodedWemBackToPlayablePcm()
        {
            const int sampleRate = 44100;
            const int channels = 2;
            var samples = Enumerable.Range(0, sampleRate * channels)
                .Select(i => (short)(Math.Sin(2 * Math.PI * 440 * (i / channels) / sampleRate) * short.MaxValue * 0.5))
                .ToArray();
            var sourceWav = CreatePcm16Wav(samples, sampleRate, channels);
            var wemBytes = global::Shared.GameFormats.Wwise.Wem.V132.WemFile.CreateFromWavBytes(sourceWav).WriteData();

            var wavBytes = AudioExplorerViewModel.ConvertWemToWav(wemBytes);

            using var reader = new NAudio.Wave.WaveFileReader(new MemoryStream(wavBytes));
            Assert.That(reader.WaveFormat.Encoding, Is.EqualTo(NAudio.Wave.WaveFormatEncoding.Pcm));
            Assert.That(reader.WaveFormat.BitsPerSample, Is.EqualTo(16));
            Assert.That(reader.WaveFormat.SampleRate, Is.EqualTo(sampleRate));
            Assert.That(reader.WaveFormat.Channels, Is.EqualTo(channels));
            Assert.That(reader.TotalTime.TotalSeconds, Is.EqualTo(1).Within(0.05));

            var decoded = new byte[reader.Length];
            reader.ReadExactly(decoded);
            var peak = Enumerable.Range(0, decoded.Length / 2).Max(i => Math.Abs((int)BitConverter.ToInt16(decoded, i * 2)));
            Assert.That(peak, Is.GreaterThan(short.MaxValue / 4), "Decoded audio should not be silent");
        }

        private static byte[] CreatePcm16Wav(short[] samples, int sampleRate, int channels)
        {
            using var stream = new MemoryStream();
            using (var writer = new NAudio.Wave.WaveFileWriter(stream, new NAudio.Wave.WaveFormat(sampleRate, 16, channels)))
                writer.WriteSamples(samples, 0, samples.Length);
            return stream.ToArray();
        }
    }
}
