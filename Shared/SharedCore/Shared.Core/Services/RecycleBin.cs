using System.Runtime.InteropServices;

namespace Shared.Core.Services
{
    internal static class RecycleBin
    {
        private static readonly Guid _recycleBinFolder = new("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
        private static readonly Guid _transferHandler = new("D5E346A1-F753-4932-B403-4574800E2498");

        public static void Move(string path)
        {
            // A shell delete with "allow undo" can permanently delete an item that Windows cannot recycle.
            var bin = SHGetKnownFolderItem(_recycleBinFolder, 0, 0, typeof(IShellItem).GUID);
            var item = SHCreateItemFromParsingName(Path.GetFullPath(path), 0, typeof(IShellItem).GUID);
            var source = item.GetParent().BindToHandler(0, _transferHandler, typeof(ITransferSource).GUID);
            var recycled = source.RecycleItem(item, bin, 0);
            if (recycled == null || Path.Exists(path))
                throw new IOException($"Windows could not move \"{path}\" to the Recycle Bin.");
        }

        [DllImport("shell32.dll", PreserveSig = false)]
        private static extern IShellItem SHGetKnownFolderItem(in Guid folder, uint flags, nint token, in Guid interfaceId);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern IShellItem SHCreateItemFromParsingName(string path, nint context, in Guid interfaceId);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            ITransferSource BindToHandler(nint context, in Guid handler, in Guid interfaceId);
            IShellItem GetParent();
        }

        [ComImport, Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITransferSource
        {
            // These methods must precede RecycleItem in the Windows COM interface.
            uint Advise(nint sink);
            void Unadvise(uint cookie);
            void SetProperties(nint properties);
            nint OpenItem(IShellItem item, uint flags, in Guid interfaceId);
            IShellItem MoveItem(IShellItem item, IShellItem destination, nint name, uint flags);
            IShellItem? RecycleItem(IShellItem item, IShellItem destination, uint flags);
        }
    }
}
