using System.IO;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    /// <summary>A folder on disk to open as a project, deleted when disposed.</summary>
    internal sealed class TemporaryProjectFolder : IDisposable
    {
        private readonly string _path = Directory.CreateTempSubdirectory("ProjectFolder_").FullName;

        public string SettingsPath => AssetEditorProjectFileService.GetDefaultPath(_path);

        public SystemFolderContainer Open() => new(SettingsPath, Game.Warhammer3, new FileSystemAccess());

        public void Dispose() => Directory.Delete(_path, true);
    }
}
