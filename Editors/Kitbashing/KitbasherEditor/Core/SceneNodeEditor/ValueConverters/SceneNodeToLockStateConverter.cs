using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Editors.KitbasherEditor.Core.SceneExplorer;
using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.ValueConverters
{
    public class SceneNodeToLockStateConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            var sceneExplorerNode = (values[2] as SceneExplorerNode);
            if (sceneExplorerNode != null && sceneExplorerNode.IsReference)
            {
                return Visibility.Visible;
            }

            var node = (values[0] as ISceneNode);
            if (node != null)
            {
                if (node.IsEditable == true)
                {
                    if (node is ISelectable selectable)
                    {
                        if (selectable.IsSelectable == false)
                        {
                            if (node is Rmv2ModelNode)
                                return Visibility.Visible;
                            if (node is Rmv2MeshNode)
                                return Visibility.Visible;
                        }
                    }
                    else if (node is GroupNode groupNode)
                    {
                        if (groupNode.IsSelectable == false && groupNode.IsLockable)
                            return Visibility.Visible;
                    }
                }
            }

            return Visibility.Collapsed;
        }

        public object[] ConvertBack(
            object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
