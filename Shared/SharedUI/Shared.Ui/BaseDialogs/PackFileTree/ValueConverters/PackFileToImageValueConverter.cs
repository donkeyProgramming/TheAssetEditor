using System;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.EmbeddedResources;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ValueConverters
{
    [ValueConversion(typeof(TreeNode), typeof(ImageSource))]
    public class PackFileToImageValueConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is TreeNode node)
            {
                if (node.NodeType == NodeType.Root)
                    return GetRootIcon(node as RootTreeNode);
                else if (node.NodeType == NodeType.Directory)
                    return IconLibrary.FolderIcon;
                if (node.NodeType == NodeType.File)
                {
                    if (IsIgnoredInSystemFolderContainer(node))
                        return IconLibrary.IgnoredFileIcon;

                    // An icon a plugin registered for the file's extension
                    var pluginIcon = TreeNodeHelper.GetRootNode(node)?.FileIcons?.Find(node.Name);
                    return pluginIcon ?? IconLibrary.FileIcon;
                }
            }

            throw new Exception("Unknown type " + value.GetType().FullName);
        }

        private static BitmapImage GetRootIcon(RootTreeNode? root)
        {
            var container = root?.Owner;

            switch(container!.ContainerType)
            {
                case PackFileContainerType.Normal:
                    return IconLibrary.NormalModPackIcon;
                case PackFileContainerType.Database:
                    return IconLibrary.DatabaseModPackIcon;
                case PackFileContainerType.SystemFolder:
                    return IconLibrary.SystemFolderModPackIcon;
                default:
                    return IconLibrary.MissingIcon;
            }
        }

        private static bool IsIgnoredInSystemFolderContainer(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            if (container == null || container.ContainerType != PackFileContainerType.SystemFolder)
                return false;

            var normalizedPath = PathNormalization.NormalizeFileName(node.GetFullPath());
            return container.PackFileSettings.IgnoredFilesWhenSerializing
                .Any(x => string.Equals(PathNormalization.NormalizeFileName(x), normalizedPath, StringComparison.OrdinalIgnoreCase));
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
