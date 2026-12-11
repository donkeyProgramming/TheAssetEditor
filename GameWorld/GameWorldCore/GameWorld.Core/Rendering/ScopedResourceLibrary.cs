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
        /// <summary>One array texture with a slice per file, at most 1024 wide. Null when none of the files can be loaded.</summary>
        Texture2D? LoadTextureArray(IReadOnlyList<string> fileNames);
    }

    public class ScopedResourceLibrary : IScopedResourceLibrary, IDisposable
    {     
        private readonly ResourceLibrary _resourceLibrary;
        private readonly IEventHub _eventHub;
        private readonly IStandardDialogs _standardDialogs;
        private readonly IGraphicsResourceCreator _graphicsResourceCreator;

        // By path; an array texture by all of its paths
        private readonly Dictionary<string, Texture2D?> _cachedTextures = [];
        private const char ArraySeparator = ';';
        private bool _isDisposed = false;

        public ScopedResourceLibrary(ResourceLibrary resourceLibrary, IEventHub eventHub, IStandardDialogs standardDialogs, IGraphicsResourceCreator graphicsResourceCreator)
        {
            _resourceLibrary = resourceLibrary;
            _eventHub = eventHub;
            _standardDialogs = standardDialogs;
            _graphicsResourceCreator = graphicsResourceCreator;
            _eventHub.Register<GraphicDeviceDisposedEvent>(this, x=> ClearTextureCache());
            _eventHub.Register<PackFileContainerManipulationEvent>(this, OnPackChanged);
        }

        public Texture2D? ForceLoadImage(PackFile image, out ImageInformation imageInformation) => _resourceLibrary.ForceLoadImage(image, out imageInformation, _graphicsResourceCreator);

        public Texture2D? LoadTexture(string fileName, bool forceRefreshTexture = false, bool fromFile = false)
        {
            var isFound = _cachedTextures.ContainsKey(fileName);
            if (forceRefreshTexture || isFound == false)
            {
                Texture2D? textureLoadResult = null;
                try
                {
                    textureLoadResult = _resourceLibrary.LoadTexture(fileName, forceRefreshTexture, fromFile, _graphicsResourceCreator);
                }
                catch (Exception ex)
                { 
                    _standardDialogs.ShowExceptionWindow(ex, $"Failed to load texture {fileName}. ForceRefreshTexture={forceRefreshTexture} FromFile={fromFile}");
                }

                _cachedTextures[fileName] = textureLoadResult;
            }

            var value = _cachedTextures[fileName];
            return value;
        }

        public Texture2D? LoadTextureArray(IReadOnlyList<string> fileNames)
        {
            var key = string.Join(ArraySeparator, fileNames);
            if (_cachedTextures.TryGetValue(key, out var cached))
                return cached;

            Texture2D? texture = null;
            try
            {
                texture = _resourceLibrary.LoadTextureArray(fileNames, _graphicsResourceCreator);
            }
            catch (Exception ex)
            {
                _standardDialogs.ShowExceptionWindow(ex, $"Failed to load textures {key}");
            }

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
                    Evict(removed.Container, removed.RemovedFiles);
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
            var changed = files.ToHashSet();
            Evict(path => container.FindFile(path) is { } file && changed.Contains(file));
        }

        void Evict(Func<string, bool> isChanged)
        {
            foreach (var (key, texture) in _cachedTextures.Where(x => x.Key.Split(ArraySeparator).Any(isChanged)).ToList())
            {
                _graphicsResourceCreator.DisposeTracked(texture);
                _cachedTextures.Remove(key);
            }
        }

        static bool IsFile(string path, string changedPath) => PathNormalization.NormalizeFileName(path) == PathNormalization.NormalizeFileName(changedPath);

        static bool IsInFolder(string path, string folder) => PathNormalization.NormalizeFileName(path).StartsWith(PathNormalization.NormalizeFileName(folder).TrimEnd('\\') + '\\');

        void ClearTextureCache()
        {
            foreach (var item in _cachedTextures)
                _graphicsResourceCreator.DisposeTracked(item.Value);
            _cachedTextures.Clear();
        }
    }
}
