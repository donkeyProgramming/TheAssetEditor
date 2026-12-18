using Shared.Core.Editors;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;

namespace Editors.TextureEditor.ViewModels
{
    public class TextureEditorViewModel : NotifyPropertyChangedImpl, IFileEditor, IDisposable
    {
        private readonly IPackFileService _pfs;
        private readonly TextureBuilder _textureBuilder;

        string _displayName = "Texture Viewer";
        public string DisplayName { get => _displayName; set => SetAndNotify(ref _displayName, value); }

        PackFile _packFile;
        public PackFile CurrentFile => _packFile;

        TexturePreviewViewModel _viewModel; // UseNotify
        public TexturePreviewViewModel ViewModel
        {
            get => _viewModel;
            set => SetAndNotify(ref _viewModel, value);
        }

        public TextureEditorViewModel(IPackFileService pfs, TextureBuilder textureBuilder)
        {
            _pfs = pfs;
            _textureBuilder = textureBuilder;
        }

        public void LoadFile(PackFile packFile)
        {
            _packFile = packFile;

            DisplayName = _packFile.Name;

            var viewModel = new TexturePreviewViewModel();
            viewModel.ImagePath.Value = _pfs.GetFullPath(_packFile);

            _textureBuilder.Build(viewModel, _packFile);
            ViewModel = viewModel;
        }

        public void ShowTextureDetailsInfo() => ViewModel.ShowTextureDetailsInfo();

        // The scope disposes this editor straight after
        public void Close() { }

        public void Dispose()
        {
            _textureBuilder.Dispose();
        }
    }
}
