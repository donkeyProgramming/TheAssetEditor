using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;

namespace GameWorld.Core.Rendering
{
    public enum ShaderTypes
    {
        Line,
        Mesh,
        TexturePreview,
        Pbr_SpecGloss,
        Pbs_MetalRough,
        BasicEffect,
        GeometryInstance,
        Glow,
        BloomFilter,
        Grid,
        VertexPoint,
        EdgeQuad,
        Particle
    }

    public class ResourceLibrary
    {
        private readonly ILogger _logger = Logging.Create<ResourceLibrary>();
        private readonly Dictionary<ShaderTypes, Effect> _cachedShaders = new();

        private readonly IPackFileService _pfs;
        private GraphicsDevice _graphicsDevice;
        private ContentManager _content;
        private bool _isInitialized = false;
        private TextureCube _pbrDiffuse;
        private TextureCube _pbrSpecular;
        private Texture2D _pbrLut;

        public ContentManager Content => _content;
        public IPackFileService PackFileService => _pfs;

        public ResourceLibrary(IPackFileService pf)
        {
            _pfs = pf;
        }

        public void Initialize(GraphicsDevice graphicsDevice, ContentManager content)
        {
            try
            {
                if (_isInitialized)
                    return;

                // Its own content manager, not the one passed in: that one asks the first editor's services for the
                // graphics device, and closing that editor's tab removes the device from them. Every shader loaded
                // after that (the VFX editor's bloom, opened after a Texture Viewer was closed) then failed.
                _content = new ContentManager(new SharedDeviceServices(graphicsDevice), content.RootDirectory);
                _graphicsDevice = graphicsDevice;

                // Load default resources
                var mr = LoadEffect("Shaders\\Pbr\\MetalRoughness\\MetalRoughness_main", ShaderTypes.Pbs_MetalRough);
                var sg = LoadEffect("Shaders\\Pbr\\SpecGloss\\SpecGloss_Main", ShaderTypes.Pbr_SpecGloss);
                LoadEffect("Shaders\\Geometry\\BasicShader", ShaderTypes.BasicEffect);
                LoadEffect("Shaders\\TexturePreview", ShaderTypes.TexturePreview);
                LoadEffect("Shaders\\LineShader", ShaderTypes.Line);
                LoadEffect("Shaders\\GridShader", ShaderTypes.Grid);
                LoadEffect("Shaders\\InstancingShader", ShaderTypes.GeometryInstance);
                LoadEffect("Shaders\\VertexPointShader", ShaderTypes.VertexPoint);
                LoadEffect("Shaders\\EdgeQuadShader", ShaderTypes.EdgeQuad);
                var particle = LoadEffect("Shaders\\Particle", ShaderTypes.Particle);

                _pbrDiffuse = _content.Load<TextureCube>("textures\\phazer\\DiffuseAmbientLightCubeMap");
                _pbrSpecular= _content.Load<TextureCube>("textures\\phazer\\SpecularAmbientLightCubemap");
                _pbrLut = _content.Load<Texture2D>("textures\\phazer\\Brdf_rgba32f_raw");
                
                mr.Parameters["tex_cube_diffuse"]?.SetValue(_pbrDiffuse);
                mr.Parameters["tex_cube_specular"]?.SetValue(_pbrSpecular);
                mr.Parameters["specularBRDF_LUT"]?.SetValue(_pbrLut);
                sg.Parameters["tex_cube_diffuse"]?.SetValue(_pbrDiffuse);
                sg.Parameters["tex_cube_specular"]?.SetValue(_pbrSpecular);
                sg.Parameters["specularBRDF_LUT"]?.SetValue(_pbrLut);
                // A lit particle takes the sky's light off the cube a model takes it off.
                particle.Parameters["AmbientCube"]?.SetValue(_pbrDiffuse);

                // Last, so the next 3D editor tries again if something failed to load
                _isInitialized = true;
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Failed to create rendering resources - {e.Message}");
                throw;
            }
        }

        // The shared device, for the content manager above
        sealed class SharedDeviceServices(GraphicsDevice graphicsDevice) : IServiceProvider, IGraphicsDeviceService
        {
            public GraphicsDevice GraphicsDevice { get; } = graphicsDevice;
            public event EventHandler<EventArgs>? DeviceCreated { add { } remove { } }
            public event EventHandler<EventArgs>? DeviceDisposing { add { } remove { } }
            public event EventHandler<EventArgs>? DeviceReset { add { } remove { } }
            public event EventHandler<EventArgs>? DeviceResetting { add { } remove { } }
            public object? GetService(Type serviceType) => serviceType == typeof(IGraphicsDeviceService) ? this : null;
        }

        public Texture2D ForceLoadImage(PackFile image, out ImageInformation imageInformation, IGraphicsResourceCreator graphicsResourceCreator = null)
        {
            return ImageLoader.LoadTextureAsTexture2d(image, _graphicsDevice, out imageInformation, graphicsResourceCreator);
        }

        public Texture2D LoadTexture(string fileName, bool forceRefreshTexture = false, bool fromFile = false, IGraphicsResourceCreator graphicsResourceCreator = null)
        {
            var texture = ImageLoader.LoadTextureAsTexture2d(fileName, _pfs, _graphicsDevice, out var _, fromFile, graphicsResourceCreator);
            return texture;
        }

        public Texture2D? LoadTextureArray(IReadOnlyList<string> fileNames, IGraphicsResourceCreator graphicsResourceCreator) => ImageLoader.LoadTextureArray(fileNames, _pfs, graphicsResourceCreator);

        public Effect LoadEffect(string fileName, ShaderTypes type)
        {
            if (_cachedShaders.TryGetValue(type, out var value))
                return value;

            var effect = _content.Load<Effect>(fileName);
            _cachedShaders[type] = effect;
            return effect;
        }

        public Effect GetStaticEffect(ShaderTypes type)
        {
            if (_cachedShaders.TryGetValue(type, out var value))
                return value;
            throw new Exception($"Shader not found: ShaderTypes::{type}");
        }

        public Texture2D? LoadTexture(TextureResourceKey key, bool fromFile, IGraphicsResourceCreator graphicsResourceCreator)
        {
            if (fromFile)
                return ImageLoader.LoadTextureAsTexture2d(key.NormalizedPath, _pfs, _graphicsDevice, out _, true, graphicsResourceCreator);

            var texture = _pfs.FindFile(key.NormalizedPath, key.Container);
            if (texture == null)
                return null;
            return ImageLoader.LoadTextureAsTexture2d(texture, _graphicsDevice, out _, graphicsResourceCreator);
        }
    }
}
