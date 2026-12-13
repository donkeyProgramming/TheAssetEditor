using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.TestUtility;
using Test.TestingUtility.Shared;

namespace GameWorld.Core.Test.Services
{
    // A change to a pack reloads the textures it touches, and only those
    [Apartment(ApartmentState.STA)]
    internal class TextureCacheTests
    {
        PackFileService _pfs = null!;
        IPackFileContainer _pack = null!;
        ScopedResourceLibrary _library = null!;
        Texture2D _a = null!;
        Texture2D _b = null!;

        [SetUp]
        public void Setup()
        {
            var device = new WpfGameMock().GraphicsDevice;
            var creator = new Mock<IGraphicsResourceCreator>();
            creator.Setup(x => x.CreateTexture2D(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<SurfaceFormat>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
                .Returns((int width, int height, bool mipMap, SurfaceFormat format, string _, string _, int _) => new Texture2D(device, width, height, mipMap, format));
            creator.Setup(x => x.DisposeTracked(It.IsAny<Texture2D>())).Callback((Texture2D? texture) => texture?.Dispose());

            Action<PackFileContainerManipulationEvent>? onPackChanged = null;
            var editorHub = new Mock<IEventHub>();
            editorHub.Setup(x => x.Register(It.IsAny<object>(), It.IsAny<Action<PackFileContainerManipulationEvent>>()))
                .Callback((object _, Action<PackFileContainerManipulationEvent> action) => onPackChanged = action);
            var globalHub = new Mock<IGlobalEventHub>();
            globalHub.Setup(x => x.PublishGlobalEvent(It.IsAny<It.IsAnyType>())).Callback(new InvocationAction(x =>
            {
                if (x.Arguments[0] is PackFileContainerManipulationEvent e)
                    onPackChanged?.Invoke(e);
            }));

            _pfs = PackFileServiceTestHelper.Create(globalHub.Object, messageDialogs: Mock.Of<IMessageDialogs>());
            _pack = _pfs.CreateNewPackFileContainer("mod", PackFileCAType.MOD, true);
            _pfs.AddFilesToPack(_pack, [File("one", "a.dds"), File("two", "b.dds")]);

            _library = new ScopedResourceLibrary(new ResourceLibrary(_pfs), editorHub.Object, Mock.Of<IStandardDialogs>(), creator.Object);
            _a = _library.LoadTexture("one/A.dds")!;
            _b = _library.LoadTexture(@"two\b.dds")!;
        }

        [TearDown]
        public void TearDown() => _library.Dispose();

        static NewPackFileEntry File(string folder, string name) => new(folder, new PackFile(name, new MemorySource(ImageLoaderTests.CreateDds(4, 0xF800))));

        PackFile Find(string path) => _pfs.FindFile(path)!;

        void AssertOnlyAWasDropped()
        {
            Assert.That(_a.IsDisposed, Is.True);
            Assert.That(_b.IsDisposed, Is.False);
            Assert.That(_library.LoadTexture(@"two\b.dds"), Is.SameAs(_b));
        }

        [Test]
        public void SavingAFile()
        {
            _pfs.SaveFile(Find(@"one\a.dds"), ImageLoaderTests.CreateDds(8, 0x001F));
            AssertOnlyAWasDropped();
            Assert.That(_library.LoadTexture("one/A.dds")!.Width, Is.EqualTo(8));
        }

        [Test]
        public void DeletingAFile() { _pfs.DeleteFile(_pack, Find(@"one\a.dds")); AssertOnlyAWasDropped(); }

        [Test]
        public void MovingAFile() { _pfs.MoveFile(_pack, Find(@"one\a.dds"), "three"); AssertOnlyAWasDropped(); }

        [Test]
        public void RenamingAFile() { _pfs.RenameFile(_pack, Find(@"one\a.dds"), "c.dds"); AssertOnlyAWasDropped(); }

        [Test]
        public void DeletingAFolder() { _pfs.DeleteFolder(_pack, "one"); AssertOnlyAWasDropped(); }

        [Test]
        public void RenamingAFolder() { _pfs.RenameDirectory(_pack, "one", "three"); AssertOnlyAWasDropped(); }

        [Test]
        public void AddingAMissingFile_LoadsIt()
        {
            Assert.That(_library.LoadTexture(@"three\c.dds"), Is.Null);
            _pfs.AddFilesToPack(_pack, [File("three", "c.dds")]);
            Assert.That(_library.LoadTexture(@"three\c.dds"), Is.Not.Null);
            Assert.That(_b.IsDisposed, Is.False);
        }

        [Test]
        public void ResourceKeys_NormalizeCaseAndSlashes()
        {
            var a = TextureResourceKey.Create(@"One/A.DDS", _pfs);
            var b = TextureResourceKey.Create("one/a.dds", _pfs);

            Assert.That(a, Is.EqualTo(b));
        }

        [Test]
        public void ResourceKeys_SamePathInTwoContainers_DoNotCollide()
        {
            var second = _pfs.CreateNewPackFileContainer("second", PackFileCAType.MOD, true);
            var firstKey = TextureResourceKey.Create("one/a.dds", _pack);
            var secondKey = TextureResourceKey.Create("one/a.dds", second);

            Assert.That(firstKey, Is.Not.EqualTo(secondKey));
        }

        [Test]
        public void Refresh_ReplacesTheCachedTexture()
        {
            var key = TextureResourceKey.Create("one/a.dds", _pack);
            var refreshed = _library.RefreshTexture(key);

            Assert.That(refreshed, Is.Not.SameAs(_a));
            Assert.That(_library.GetTexture(key), Is.SameAs(refreshed));
            Assert.That(_a.IsDisposed, Is.True);
        }

        [Test]
        public void MissingTexture_IsNotCachedAsSuccess()
        {
            var key = TextureResourceKey.Create("missing/a.dds", _pack);

            Assert.That(_library.LoadTexture(key), Is.Null);
            Assert.That(_library.GetTexture(key), Is.Null);
        }

        [Test]
        public void TextureArrayKeys_AreCollisionSafe()
        {
            var a = TextureResourceKey.Create("one/a.dds", _pack);
            var b = TextureResourceKey.Create("two/b.dds", _pack);
            var c = TextureResourceKey.Create("one/a.dds;two", _pack);
            var d = TextureResourceKey.Create("b.dds", _pack);

            var first = TextureResourceKey.CreateArrayCacheKey([a, b]);
            var second = TextureResourceKey.CreateArrayCacheKey([c, d]);

            Assert.That(first, Is.Not.EqualTo(second));
        }

        [Test]
        public void ClosingThePack_DropsEverything()
        {
            _pfs.UnloadPackContainer(_pack);
            Assert.That(_a.IsDisposed, Is.True);
            Assert.That(_b.IsDisposed, Is.True);
        }
    }
}
