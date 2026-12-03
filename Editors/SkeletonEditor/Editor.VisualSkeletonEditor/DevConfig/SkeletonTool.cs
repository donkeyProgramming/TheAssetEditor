using CommunityToolkit.Diagnostics;
using Shared.Core.DevConfig;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;
using Shared.EmbeddedResources;

namespace Editor.VisualSkeletonEditor.DevConfig
{
    internal class SkeletonTool : IDeveloperConfiguration
    {
        private readonly IEditorManager _editorCreator;
        private readonly IPackFileContainerLoader _packFileContainerLoader;
        private readonly IPackFileService _packFileService;

        public SkeletonTool(IEditorManager editorCreator, IPackFileContainerLoader packFileContainerLoader, IPackFileService packFileService)
        {
            _editorCreator = editorCreator;
            _packFileContainerLoader = packFileContainerLoader;
            _packFileService = packFileService;
        }

        public void OverrideSettings(ApplicationSettings currentSettings)
        {
            currentSettings.CurrentGame = GameTypeEnum.Warhammer3;
            currentSettings.ShowCAWemFiles = false;
            currentSettings.LoadCaPacksByDefault = false;

            var packFile = ResourceLoader.GetDevelopmentDataFolder() + "\\Karl_and_celestialgeneral.pack";
            var container = _packFileContainerLoader.CreateFromPackFile(PackFileContainerType.Normal, packFile, true);
            Guard.IsNotNull(container, "Failed to load pack file container for development config.");   
            container.IsCaPackFile = true;
            _packFileService.AddContainer(container);
        }

        public void OpenFileOnLoad()
        {
            var file = _packFileService.FindFile("animations\\skeletons\\humanoid01.anim");
            _editorCreator.CreateFromFile(file, SkeletonEditorPlugin.SkeletonEditor);
        }
    }
}
