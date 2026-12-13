using Microsoft.Xna.Framework.Graphics;
using Shared.Core.Events;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace GameWorld.Core.Rendering
{
    public interface IScopedResourceLibrary
    {
        /// <summary>The given file itself, uncached; a path could belong to several packs.</summary>
        Texture2D? ForceLoadImage(PackFile image, out ImageInformation imageInformation);
        Effect GetStaticEffect(ShaderTypes type);
        Texture2D? LoadTexture(string fileName, bool forceRefreshTexture = false, bool fromFile = false);
        Texture2D? GetTexture(TextureResourceKey key);
        Texture2D? LoadTexture(TextureResourceKey key, bool forceRefreshTexture = false, bool fromFile = false);
        Texture2D? RefreshTexture(TextureResourceKey key, bool fromFile = false);
        /// <summary>One array texture with a slice per file, at most 1024 wide. Null when none of the files can be loaded.</summary>
        Texture2D? LoadTextureArray(IReadOnlyList<string> fileNames);
        Texture2D? LoadTextureArray(IReadOnlyList<TextureResourceKey> keys);
    }

    public class ScopedResourceLibrary : IScopedResourceLibrary, IDisposable
    {     
        private readonly ResourceLibrary _resourceLibrary;
        private readonly IEventHub _eventHub;
        private readonly IStandardDialogs _standardDialogs;
        private readonly IGraphicsResourceCreator _graphicsResourceCreator;

        // By path; an array texture by all of its paths
        private readonly Dictionary<string, Texture2D> _cachedTextures = [];
        private bool _isDisposed = false;

        public ScopedResourceLibrary(ResourceLibrary resourceLibrary, IEventHub eventHub, IStandardDialogs standardDialogs, IGraphicsResourceCreator graphicsResourceCreator)
        {
            _resourceLibrary = resourceLibrary;
            _eventHub = eventHub;
            _standardDialogs = standardDialogs;
            _graphicsResourceCreator = graphicsResourceCreator;
            _eventHub.Register<PackFileContainerManipulationEvent>(this, OnPackChanged);
        }

        public Texture2D? ForceLoadImage(PackFile image, out ImageInformation imageInformation) => _resourceLibrary.ForceLoadImage(image, out imageInformation, _graphicsResourceCreator);

        public Texture2D? LoadTexture(string fileName, bool forceRefreshTexture = false, bool fromFile = false)
        {
            var key = TextureResourceKey.Create(fileName, _resourceLibrary.PackFileService);
            return LoadTexture(key, forceRefreshTexture, fromFile);
        }

        public Texture2D? GetTexture(TextureResourceKey key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return _cachedTextures.TryGetValue(key.CacheKey, out var texture) ? texture : null;
        }

        public Texture2D? LoadTexture(TextureResourceKey key, bool forceRefreshTexture = false, bool fromFile = false)
        {
            ArgumentNullException.ThrowIfNull(key);
            if (!forceRefreshTexture && _cachedTextures.TryGetValue(key.CacheKey, out var cached))
                return cached;

            return RefreshTexture(key, fromFile);
        }

        public Texture2D? RefreshTexture(TextureResourceKey key, bool fromFile = false)
        {
            ArgumentNullException.ThrowIfNull(key);
            if (_cachedTextures.TryGetValue(key.CacheKey, out var oldTexture))
            {
                _graphicsResourceCreator.DisposeTracked(oldTexture);
                _cachedTextures.Remove(key.CacheKey);
            }

            Texture2D? textureLoadResult = null;
            try
            {
                textureLoadResult = _resourceLibrary.LoadTexture(key, fromFile, _graphicsResourceCreator);
            }
            catch (Exception ex)
            {
                _standardDialogs.ShowExceptionWindow(ex, $"Failed to load texture {key.NormalizedPath}. FromFile={fromFile}");
            }

            // Missing and decode/load failures are not cached as successes.
            if (textureLoadResult != null)
                _cachedTextures[key.CacheKey] = textureLoadResult;
            return textureLoadResult;
        }

        public Texture2D? LoadTextureArray(IReadOnlyList<string> fileNames)
        {
            var keys = fileNames.Select(x => TextureResourceKey.Create(x, _resourceLibrary.PackFileService)).ToList();
            return LoadTextureArray(keys);
        }

        public Texture2D? LoadTextureArray(IReadOnlyList<TextureResourceKey> keys)
        {
            var key = CreateArrayCacheKey(keys);
            if (_cachedTextures.TryGetValue(key, out var cached))
                return cached;

            Texture2D? texture = null;
            try
            {
                var paths = keys.Select(x => x.NormalizedPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                texture = _resourceLibrary.LoadTextureArray(paths, _graphicsResourceCreator);
            }
            catch (Exception ex)
            {
                _standardDialogs.ShowExceptionWindow(ex, $"Failed to load textures {key}");
            }

            if (texture != null)
                _cachedTextures[key] = texture;
            return texture;
        }

        public Effect GetStaticEffect(ShaderTypes type) => _resourceLibrary.GetStaticEffect(type);

        public void Dispose()
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            ClearTextureCache();
            _eventHub.UnRegister(this);
        }

        // Drops the textures whose files changed. A path may also have had no file, and have one now, or the other way round.
        void OnPackChanged(PackFileContainerManipulationEvent e)
        {
            switch (e)
            {
                case PackFileContainerFilesAddedEvent added:
                    Evict(added.Container, added.AddedFiles);
                    break;
                case PackFileContainerFilesUpdatedEvent updated:
                    Evict(updated.Container, updated.ChangedFiles);
                    break;
                case PackFileContainerFilesChangedOnDiskEvent changed:
                    Evict(changed.Container, changed.ChangedFiles);
                    break;
                case PackFileContainerFilesRemovedEvent removed:
                    Evict(path => removed.RemovedPaths.Any(x => IsFile(path, x)));
                    break;
                case PackFileContainerFileRenamedEvent renamed:
                    Evict(path => IsFile(path, renamed.OldPath) || IsFile(path, renamed.NewPath));
                    break;
                case PackFileContainerFolderRemovedEvent removed:
                    Evict(path => IsInFolder(path, removed.Folder));
                    break;
                case PackFileContainerFolderRenamedEvent renamed:
                    Evict(path => IsInFolder(path, renamed.OldNodePath) || IsInFolder(path, renamed.NewNodePath));
                    break;
                default: // a whole pack came, went or was reloaded
                    ClearTextureCache();
                    break;
            }
        }

        void Evict(IPackFileContainer container, List<PackFile> files)
        {
            var changed = files
                .Select(file => PathNormalization.NormalizeFileName(container.GetFullPath(file) ?? file.Name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var containerIdentity = $"{container.ContainerType}:{container.Name}:{container.SystemFilePath ?? string.Empty}";
            Evict(cacheKey => changed.Any(path =>
                cacheKey == $"{containerIdentity}|{path}" ||
                cacheKey.Contains($"|{containerIdentity}|{path}|", StringComparison.OrdinalIgnoreCase) ||
                cacheKey.EndsWith($"|{containerIdentity}|{path}", StringComparison.OrdinalIgnoreCase)));
        }

        void Evict(Func<string, bool> isChanged)
        {
            foreach (var (key, texture) in _cachedTextures.Where(x => isChanged(x.Key)).ToList())
            {
                _graphicsResourceCreator.DisposeTracked(texture);
                _cachedTextures.Remove(key);
            }
        }

        static bool IsFile(string path, string changedPath) => CacheKeyContainsPath(path, changedPath);

        static bool IsInFolder(string path, string folder)
        {
            var normalizedFolder = PathNormalization.NormalizeDirectoryPath(folder);
            var cacheNormalized = PathNormalization.NormalizeFileName(path);
            return cacheNormalized.Contains("\\" + normalizedFolder + "\\", StringComparison.OrdinalIgnoreCase) ||
                   cacheNormalized.Contains("|" + normalizedFolder + "\\", StringComparison.OrdinalIgnoreCase) ||
                   cacheNormalized.EndsWith("\\" + normalizedFolder, StringComparison.OrdinalIgnoreCase) ||
                   cacheNormalized.EndsWith("|" + normalizedFolder, StringComparison.OrdinalIgnoreCase);
        }

        static bool CacheKeyContainsPath(string cacheKey, string changedPath)
        {
            var normalizedChanged = PathNormalization.NormalizeFileName(changedPath);
            var normalizedKey = PathNormalization.NormalizeFileName(cacheKey);
            return normalizedKey == normalizedChanged ||
                   normalizedKey.EndsWith("|" + normalizedChanged, StringComparison.OrdinalIgnoreCase) ||
                   normalizedKey.Contains("|" + normalizedChanged + "|", StringComparison.OrdinalIgnoreCase);
        }

        void ClearTextureCache()
        {
            foreach (var item in _cachedTextures)
                _graphicsResourceCreator.DisposeTracked(item.Value);
            _cachedTextures.Clear();
        }

        static string CreateArrayCacheKey(IReadOnlyList<TextureResourceKey> keys)
        {
            var unique = keys.Select(x => x.CacheKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return "array|" + string.Concat(unique.Select(x => $"{x.Length}:{x}|"));
        }
    }
}
