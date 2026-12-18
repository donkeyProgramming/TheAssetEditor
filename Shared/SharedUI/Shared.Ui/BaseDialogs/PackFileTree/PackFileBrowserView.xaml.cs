using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Shared.Ui.Common;

namespace Shared.Ui.BaseDialogs.PackFileTree
{
    public partial class PackFileBrowserView : UserControl
    {
        public PackFileBrowserView()
        {
            InitializeComponent();
        }

        Point _lastMouseDown;
        TreeNode? _draggedItem;
        TreeViewItem? _lastClickedItem;
        int _lastClickTimestamp;
        const int DoubleClickThresholdMs = 500;

        public System.Windows.Controls.ContextMenu CustomContextMenu
        {
            get { return (System.Windows.Controls.ContextMenu)GetValue(CustomContextMenuProperty); }
            set { SetValue(CustomContextMenuProperty, value); }
        }

        // Asked each time, so the tooltip follows the file's content. No content cancels the tooltip, and the
        // empty placeholder goes back so the next hover asks again.
        private void Node_ToolTipOpening(object sender, ToolTipEventArgs e)
        {
            if (sender is not FrameworkElement element)
                return;

            var content = (DataContext as PackFileBrowserViewModel)?.GetTooltip(element.DataContext as TreeNode);
            if (content == null)
            {
                element.ToolTip = string.Empty;
                e.Handled = true;
                return;
            }

            element.ToolTip = content;
        }

        // `*` expands everything below the selected node, which for the game packs is about a million nodes
        private void TreeView_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Multiply && (sender as TreeView)?.SelectedItem is TreeNode node && node.CanExpandAll == false)
                e.Handled = true;
        }

        private void TreeView_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                var item = (TreeViewItem)sender;

                // PreviewMouseLeftButtonDown tunnels through all ancestor TreeViewItems.
                // Only process the innermost (actual clicked) TreeViewItem.
                var sourceItem = FindParentTreeViewItem(e.OriginalSource as DependencyObject);
                if (!ReferenceEquals(sourceItem, item))
                    return;

                var now = e.Timestamp;
                var isSecondClickOnSameItem = ReferenceEquals(_lastClickedItem, item) &&
                    (now - _lastClickTimestamp) <= DoubleClickThresholdMs;

                if (isSecondClickOnSameItem)
                {
                    _lastClickedItem = null;
                    _lastClickTimestamp = 0;
                    _draggedItem = null;

                    if (DataContext is PackFileBrowserViewModel viewModel && item.DataContext is TreeNode node)
                    {
                        var command = viewModel.DoubleClickCommand;
                        if (command.CanExecute(node))
                            command.Execute(node);

                        e.Handled = true;
                        return;
                    }
                }

                _lastClickedItem = item;
                _lastClickTimestamp = now;

                _lastMouseDown = e.GetPosition(tvParameters);

                _draggedItem = item.DataContext as TreeNode;
            }
        }

        // Without this, the item stays the dragged one until the mouse moves over the tree again. A press on another
        // file can arrive first (the menu has the mouse after a tap on Alt) and would move the old file there.
        private void TreeView_MouseUp(object sender, MouseButtonEventArgs e) => _draggedItem = null;

        private static TreeViewItem? FindParentTreeViewItem(DependencyObject? current)
        {
            while (current != null)
            {
                if (current is TreeViewItem treeViewItem)
                    return treeViewItem;

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        public void TriggerPreviewKeyDown()
        {
            var args = new KeyEventArgs(InputManager.Current.PrimaryKeyboardDevice, PresentationSource.FromVisual(this), 0, Key.F)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };

            if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && args.Key == Key.F)
            {
                FilterTextBoxItem.Focus();
                FilterTextBoxItem.SelectAll();
                args.Handled = true;
            }
        }

        private void treeView_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                var currentPosition = e.GetPosition(tvParameters);

                if (Math.Abs(currentPosition.X - _lastMouseDown.X) > 10.0 ||
                    Math.Abs(currentPosition.Y - _lastMouseDown.Y) > 10.0)
                {
                    if (_draggedItem != null)
                    {
                        if (DataContext is PackFileBrowserViewModel viewModel)
                        {
                            var dragData = viewModel.FindPackFile(_draggedItem) ?? tvParameters.SelectedValue;
                            DragDrop.DoDragDrop(tvParameters, dragData, DragDropEffects.Move);
                        }
                        else
                        {
                            DragDrop.DoDragDrop(tvParameters, tvParameters.SelectedValue, DragDropEffects.Move);
                        }

                        _draggedItem = null;
                    }
                }
            }
            else
            {
                _draggedItem = null;
            }
        }

        private void treeView_Drop(object sender, DragEventArgs e)
        {
            if (DataContext is IDropTarget<TreeNode> dropContainer)
            {
                if (_draggedItem == null)
                    return;

                var dropTargetItem = sender as TreeViewItem;
                var dropTargetNode = dropTargetItem?.DataContext as TreeNode;
                if (dropTargetNode == null)
                    return;

                if (dropContainer.AllowDrop(_draggedItem, dropTargetNode))
                {
                    dropContainer.Drop(_draggedItem, dropTargetNode);
                    e.Effects = DragDropEffects.None;
                    e.Handled = true;
                }
            }
        }

        private void ClearButtonClick(object sender, RoutedEventArgs e)
        {
            FilterTextBoxItem.Focus();
        }

        private void TreeViewItem_PreviewMouseRightButtonDown(object sender, MouseEventArgs e)
        {
            var item = sender as TreeViewItem;
            if (item != null)
            {
                item.Focus();
                e.Handled = true;
            }
        }

        public static readonly DependencyProperty CustomContextMenuProperty = DependencyProperty.Register("CustomContextMenu", typeof(System.Windows.Controls.ContextMenu), typeof(PackFileBrowserView), new UIPropertyMetadata(null));
    }
}
