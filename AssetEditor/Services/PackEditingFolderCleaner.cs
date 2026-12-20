using Shared.Core.PackFiles.Utility;
using Shared.Core.Plugins;

namespace AssetEditor.Services
{
    /// <summary>Deletes the folders of packs edited before that opening the pack again can't carry on in, as the pack has
    /// gone or changed since. Folders another running AssetEditor is using are left.</summary>
    public class PackEditingFolderCleaner(PackEditingContainerFactory packEditingContainerFactory) : IStartupTask
    {
        public void Run()
        {
            var root = packEditingContainerFactory.Root;
            Task.Run(() => PackEditingFolder.DeleteUnusable(root));
        }
    }
}
