using System.Runtime.InteropServices;

namespace Shared.Core.Services
{
    internal static class RecycleBin
    {
        private const uint FileSystemPath = 0x80058000;

        private static readonly Guid _recycleBinFolder = new("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
        private static readonly Guid _transferHandler = new("D5E346A1-F753-4932-B403-4574800E2498");

        public static RecycledItem Move(string path)
        {
            // A shell delete with "allow undo" can permanently delete an item that Windows cannot recycle.
            var bin = SHGetKnownFolderItem(_recycleBinFolder, 0, 0, typeof(IShellItem).GUID);
            var item = CreateItem(Path.GetFullPath(path));
            // With the capitals it has on disk, which the path may not have
            var originalPath = item.GetDisplayName(FileSystemPath);
            var recycled = GetTransferSource(item).RecycleItem(item, bin, 0);
            if (recycled == null || Path.Exists(path))
                throw new IOException($"Windows could not move \"{path}\" to the Recycle Bin.");

            return new RecycledItem(recycled.GetDisplayName(FileSystemPath), originalPath);
        }

        public static void Restore(RecycledItem recycledItem)
        {
            var (recycledPath, path) = recycledItem;
            var item = CreateItem(recycledPath);
            var folder = CreateItem(Path.GetDirectoryName(Path.GetFullPath(path))!);
            GetTransferSource(item).MoveItem(item, folder, Path.GetFileName(path), 0);
            if (Path.Exists(recycledPath) || !Path.Exists(path))
                throw new IOException($"Windows could not restore \"{path}\" from the Recycle Bin.");

            // Windows keeps an item's original path in a second file, which moving the item leaves behind
            var recycledName = Path.GetFileName(recycledPath);
            if (recycledName.StartsWith("$R", StringComparison.OrdinalIgnoreCase))
                TryDelete(Path.Combine(Path.GetDirectoryName(recycledPath)!, "$I" + recycledName[2..]));
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Logging.CreateStatic(typeof(RecycleBin)).Here().Warning(exception, $"Could not delete \"{path}\"");
            }
        }

        private static IShellItem CreateItem(string path) => SHCreateItemFromParsingName(path, 0, typeof(IShellItem).GUID);

        private static ITransferSource GetTransferSource(IShellItem item) =>
            item.GetParent().BindToHandler(0, _transferHandler, typeof(ITransferSource).GUID);

        [DllImport("shell32.dll", PreserveSig = false)]
        private static extern IShellItem SHGetKnownFolderItem(in Guid folder, uint flags, nint token, in Guid interfaceId);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern IShellItem SHCreateItemFromParsingName(string path, nint context, in Guid interfaceId);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            ITransferSource BindToHandler(nint context, in Guid handler, in Guid interfaceId);
            IShellItem GetParent();
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetDisplayName(uint form);
        }

        [ComImport, Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITransferSource
        {
            // These methods must precede RecycleItem in the Windows COM interface.
            uint Advise(nint sink);
            void Unadvise(uint cookie);
            void SetProperties(nint properties);
            nint OpenItem(IShellItem item, uint flags, in Guid interfaceId);
            IShellItem MoveItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags);
            IShellItem? RecycleItem(IShellItem item, IShellItem destination, uint flags);
        }
    }
}
