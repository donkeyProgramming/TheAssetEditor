using System;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;

namespace Editors.TextureEditor.ViewModels
{
    public class TextureEditorViewModel : NotifyPropertyChangedImpl, IEditorInterface, IFileEditor, IDisposable
    {
        private readonly IPackFileService _pfs;
        private readonly TextureBuilder _textureBuilder;

        string _displayName = "Texture Viewer";
        public string DisplayName { get => _displayName; set => SetAndNotify(ref _displayName, value); }

        // A texture picked from the loaded packs, the way a tab opened from the Tools menu gets one
        public System.Windows.Input.ICommand OpenCommand { get; }

        void Open()
        {
            var result = _dialogs.DisplayBrowseDialog([".dds", ".png", ".jpeg"]);
            if (result.Result && result.File != null)
                LoadFile(result.File);
        }

        PackFile _packFile;
        public PackFile CurrentFile => _packFile;

        TexturePreviewViewModel _viewModel; // UseNotify
        public TexturePreviewViewModel ViewModel
        {
            get => _viewModel;
            set => SetAndNotify(ref _viewModel, value);
        }



        private readonly Shared.Core.Services.IStandardDialogs _dialogs;

        public TextureEditorViewModel(IPackFileService pfs, TextureBuilder textureBuilder, Shared.Core.Services.IStandardDialogs dialogs)
        {
            _pfs = pfs;
            _textureBuilder = textureBuilder;
            _dialogs = dialogs;
            OpenCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(Open);
        }

        public void LoadFile(PackFile packFile)
        {
            _packFile = packFile;

            DisplayName = _packFile.Name;

            var viewModel = new TexturePreviewViewModel();
            viewModel.ImagePath.Value = _pfs.GetFullPath(_packFile);

            _textureBuilder.Build(viewModel, _pfs.GetFullPath(_packFile));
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
