using GameWorld.Core.Utility;
using GameWorld.Core.WpfWindow.Events;
using Microsoft.Xna.Framework.Graphics;
using Shared.Core.Events;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace GameWorld.Core.Services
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

        private readonly Dictionary<string, Texture2D?> _cachedTextures = [];
        private bool _isDisposed = false;

        public ScopedResourceLibrary(ResourceLibrary resourceLibrary, IEventHub eventHub, IStandardDialogs standardDialogs, IGraphicsResourceCreator graphicsResourceCreator)
        {
            _resourceLibrary = resourceLibrary;
            _eventHub = eventHub;
            _standardDialogs = standardDialogs;
            _graphicsResourceCreator = graphicsResourceCreator;
            _eventHub.Register<GraphicDeviceDisposedEvent>(this, x=> ClearTextureCache());
            _eventHub.Register<PackFileContainerManipulationEvent>(this, x => ClearTextureCache());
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
            var key = string.Join(';', fileNames);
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

        void ClearTextureCache()
        {
            foreach (var item in _cachedTextures)
                _graphicsResourceCreator.DisposeTracked(item.Value);
            _cachedTextures.Clear();
        }
    }
}
