using GameWorld.Core.SceneNodes;
using Shared.Core.Events;
using Shared.Core.PackFiles;

namespace Editors.KitbasherEditor.UiCommands
{
    public class CopyTexturesToPackCommand : IAeCommand
    {
        private readonly IPackFileService _packFileService;
        private MainEditableNode _mainNode = null!;

        public CopyTexturesToPackCommand(IPackFileService packFileService)
        {
            _packFileService = packFileService;
        }

        public void Configure(MainEditableNode mainNode)
        {
            _mainNode = mainNode;
        }

        public void Execute()
        {
            var meshes = _mainNode.GetMeshesInLod(0, false);
            var materials = meshes.Select(x => x.RmvMaterial);
            var allTextures = materials.SelectMany(x => x.GetAllTextures());
            var distinctTextures = allTextures.DistinctBy(x => x.Path);

            foreach (var tex in distinctTextures)
            {
                var file = _packFileService.FindFile(tex.Path);
                if (file != null)
                {
                    var sourcePackContainer = _packFileService.GetPackFileContainer(file);
                    _packFileService.CopyFileFromOtherPackFile(sourcePackContainer, tex.Path, _packFileService.GetActiveContainer());
                }
            }
        }
    }
}
