using Shared.Core.PackFiles.Models;

namespace Shared.Core.PackFiles.Utility
{
    public static class PackFileServiceUtility
    {
        public static List<PackFile> GetAllAnimPacks(IPackFileService pfs)
        {
            var animPacks = pfs.FindAllWithExtention(".animpack").Select(x => x.Pack).ToList();
            var itemsToRemove = animPacks.Where(x => pfs.GetFullPath(x).Contains("animation_culture_packs", StringComparison.InvariantCultureIgnoreCase)).ToList();
            foreach (var item in itemsToRemove)
                animPacks.Remove(item);

            return animPacks;
        }
    }
}
