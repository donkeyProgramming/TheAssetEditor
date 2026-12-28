using System.Runtime.CompilerServices;
using Editors.KitbasherEditor.UvEditor.Textures;
using GameWorld.Core.SceneNodes;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.UvEditor.Presentation
{
    /// <summary>What the canvas draws behind the mesh: the selected texture, its channel toggles, the grid and the repeat. Nothing here touches the mesh.</summary>
    public sealed class UvTextureDisplay(IPackFileService packFileService, LocalizationManager localization) : NotifyPropertyChangedImpl
    {
        private readonly Dictionary<string, (UvTextureImage? Image, string Error)> _imageCache = new(StringComparer.OrdinalIgnoreCase);
        private IReadOnlyList<UvTextureOption> _textures = [];
        private UvTextureOption? _selectedTexture;
        private bool _showRed = true;
        private bool _showGreen = true;
        private bool _showBlue = true;
        private bool _showAlpha = true;
        private bool _showGrid = true;
        private bool _showRepeat = true;
        private string _textureError = "";

        /// <summary>The texture, its channel toggles, the grid or the repeat changed.</summary>
        public event Action? Changed;

        /// <summary>The textures of the mesh material, after the entry that shows no texture.</summary>
        public IReadOnlyList<UvTextureOption> Textures { get => _textures; private set => SetAndNotify(ref _textures, value); }

        public UvTextureOption? SelectedTexture
        {
            get => _selectedTexture;
            set
            {
                if (value == null || Equals(_selectedTexture, value))
                    return;

                _selectedTexture = value;
                NotifyPropertyChanged(nameof(SelectedTexture));
                LoadSelectedTexture();
            }
        }

        /// <summary>The decoded selected texture, or null when none is selected or it could not be read.</summary>
        public UvTextureImage? TextureImage { get; private set; }

        /// <summary>Counts every change that needs the displayed bitmap to be rebuilt.</summary>
        public int TextureVersion { get; private set; }

        public string TextureError { get => _textureError; private set => SetAndNotify(ref _textureError, value); }

        public UvChannelMask ChannelMask => new(_showRed, _showGreen, _showBlue, _showAlpha);

        public bool ShowRed { get => _showRed; set => SetMask(ref _showRed, value); }
        public bool ShowGreen { get => _showGreen; set => SetMask(ref _showGreen, value); }
        public bool ShowBlue { get => _showBlue; set => SetMask(ref _showBlue, value); }
        public bool ShowAlpha { get => _showAlpha; set => SetMask(ref _showAlpha, value); }

        public bool ShowRepeat { get => _showRepeat; set => SetFlag(ref _showRepeat, value); }
        public bool ShowGrid { get => _showGrid; set => SetFlag(ref _showGrid, value); }

        /// <summary>Lists the textures of the mesh material and shows the first one.</summary>
        public void Load(Rmv2MeshNode mesh)
        {
            var options = new List<UvTextureOption> { new(localization.Get("KitbashTool.UvEditor.NoTexture"), null) };
            options.AddRange(UvMeshTextures.From(mesh.Material?.Capabilities).Select(slot => new UvTextureOption(slot.DisplayName, slot)));
            Textures = options;

            _selectedTexture = options.Count > 1 ? options[1] : options[0];
            NotifyPropertyChanged(nameof(SelectedTexture));
            LoadSelectedTexture();
        }

        private void SetFlag(ref bool field, bool value, [CallerMemberName] string name = "")
        {
            if (field == value)
                return;

            field = value;
            NotifyPropertyChanged(name);
            Changed?.Invoke();
        }

        private void SetMask(ref bool field, bool value, [CallerMemberName] string name = "")
        {
            if (field == value)
                return;

            field = value;
            NotifyPropertyChanged(name);
            TextureVersion++;
            Changed?.Invoke();
        }

        private void LoadSelectedTexture()
        {
            TextureError = "";
            TextureImage = null;

            var slot = _selectedTexture?.Slot;
            if (slot != null)
            {
                if (!_imageCache.TryGetValue(slot.Path, out var cached))
                {
                    cached = ReadTexture(slot.Path);
                    _imageCache[slot.Path] = cached;
                }

                TextureImage = cached.Image;
                TextureError = cached.Error;
            }

            TextureVersion++;
            Changed?.Invoke();
        }

        private (UvTextureImage? Image, string Error) ReadTexture(string path)
        {
            var file = packFileService.FindFile(path);
            if (file == null)
                return (null, string.Format(localization.Get("KitbashTool.UvEditor.TextureNotFound"), path));

            try
            {
                return (UvTextureImage.FromImageBytes(file.DataSource.ReadData()), "");
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                return (null, string.Format(localization.Get("KitbashTool.UvEditor.TextureFailed"), path, e.Message));
            }
        }
    }
}
