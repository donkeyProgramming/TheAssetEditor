using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AssetEditor.WindowsTitleMenu;
using Shared.Core.Editors;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.Common;

namespace AssetEditor.Views
{
    public partial class MainWindow : Window
    {
        Point _lastMouseDown;
        IEditor _draggedItem;

        private readonly LocalizationManager _localizationManager;
        private readonly EditFocus _editFocus;

        public MainWindow(LocalizationManager localizationManager, EditFocus editFocus)
        {
            _localizationManager = localizationManager;
            _editFocus = editFocus;

            InitializeComponent();
            TrackEditFocus(EditorsTabControl, EditArea.Editor);
            TrackEditFocus(FileExplorer, EditArea.FileExplorer);
            TrackEditFocus(PluginPanels, EditArea.PluginPanel);

            SourceInitialized += OnSourceInitialized;

            KeyDown += MainWindow_KeyDown;
            DataContextChanged += OnDataContextChanged;
        }

        private void TrackEditFocus(FrameworkElement control, EditArea area)
        {
            control.AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(Activate), true);
            control.AddHandler(GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(Activate), true);
            control.IsVisibleChanged += (_, _) =>
            {
                if (!control.IsVisible && _editFocus.Area == area)
                    _editFocus.Area = null;
            };

            void Activate(object sender, RoutedEventArgs e) => _editFocus.Area = area;
        }

        bool _pluginShortcutsBound;

        // Plugin menu items' shortcuts, on the window, so they work wherever the focus is, unless the focused control
        // uses the key itself (it marks the key handled, and the window's bindings never see it)
        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_pluginShortcutsBound || e.NewValue is not ViewModels.MainViewModel { MenuBar: { } menuBar })
                return;
            _pluginShortcutsBound = true;

            foreach (var item in menuBar.GetPluginShortcuts())
                InputBindings.Add(new KeyBinding(item.Command, item.Shortcut));
        }

        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl))
            {
                if (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift))
                {
                    if (e.Key == Key.F)
                    {
                        var packFileBrowserView = FindChild<PackFileBrowserView>(this);
                        packFileBrowserView?.TriggerPreviewKeyDown();
                    }
                }
            }
        }

        private void TabContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ViewModels.MainViewModel main)
                return;

            WpfHelpers.CommitFocusedTextBox(this);
            main.SaveEditorCommand.NotifyCanExecuteChanged();
            main.SaveEditorAsCommand.NotifyCanExecuteChanged();
        }

        private void TabItem_MouseDown(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (e.ChangedButton == MouseButton.Left)
                {
                    _lastMouseDown = e.GetPosition(EditorsTabControl);

                    var item = (TabItem)sender;
                    item.Focusable = true;
                    item.Focus();
                    item.Focusable = false;

                    _draggedItem = item.DataContext as IEditor;
                }
            }
            catch
            {
            }
        }

        private void TabItem_MouseMove(object sender, MouseEventArgs e)
        {
            try
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    var currentPosition = e.GetPosition(EditorsTabControl);

                    if ((Math.Abs(currentPosition.X - _lastMouseDown.X) > 10.0) ||
                        (Math.Abs(currentPosition.Y - _lastMouseDown.Y) > 10.0))
                    {
                        if (_draggedItem != null)
                            DragDrop.DoDragDrop(EditorsTabControl, EditorsTabControl.SelectedValue, DragDropEffects.Move);
                    }
                }
                else
                    _draggedItem = null;
            }
            catch
            {
            }
        }

        private void TabItem_Drop(object sender, DragEventArgs e)
        {
            try
            {
                var dropTargetItem = sender as TabItem;
                var pos = e.GetPosition(dropTargetItem);
                var insertAfterTargetNode = pos.X - dropTargetItem.ActualWidth / 2 > 0;

                if (DataContext is IDropTarget<IEditor, bool> dropContainer)
                {
                    if (_draggedItem == null)
                        return;

                    if (dropTargetItem?.DataContext is not IEditor dropTargetNode)
                        return;

                    if (dropContainer.AllowDrop(_draggedItem, dropTargetNode, insertAfterTargetNode))
                    {
                        dropContainer.Drop(_draggedItem, dropTargetNode, insertAfterTargetNode);
                        e.Effects = DragDropEffects.None;
                        e.Handled = true;
                    }
                }
            }
            catch
            {
            }
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            var source = (HwndSource)PresentationSource.FromVisual(this);
            source.AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (msg)
            {
                case NativeHelpers.WM_NCHITTEST:
                    if (NativeHelpers.IsSnapLayoutEnabled())
                    {
                        // Return HTMAXBUTTON when the mouse is over the maximize/restore button
                        var point = PointFromScreen(new Point(lParam.ToInt32() & 0xFFFF, lParam.ToInt32() >> 16));
                        if (WpfHelpers.GetElementBoundsRelativeToWindow(maximizeRestoreButton, this).Contains(point))
                        {
                            handled = true;
                            // Apply hover button style
                            maximizeRestoreButton.Background = (Brush)App.Current.Resources["TitleBar.Button.MouseOver.Background"];
                            maximizeRestoreButton.Foreground = (Brush)App.Current.Resources["TitleBar.Button.MouseOver.Foreground"];
                            return new IntPtr(NativeHelpers.HTMAXBUTTON);
                        }
                        else
                        {
                            // Apply default button style (cursor is not on the button)
                            maximizeRestoreButton.Background = (Brush)App.Current.Resources["TitleBar.Button.Background"];
                            maximizeRestoreButton.Foreground = (Brush)App.Current.Resources["TitleBar.Button.Foreground"];
                        }
                    }
                    break;
                case NativeHelpers.WM_NCLBUTTONDOWN:
                    if (NativeHelpers.IsSnapLayoutEnabled())
                    {
                        if (wParam.ToInt32() == NativeHelpers.HTMAXBUTTON)
                        {
                            handled = true;
                            // Apply pressed button style
                            maximizeRestoreButton.Background = (Brush)App.Current.Resources["TitleBar.Button.Pressed.Background"];
                            maximizeRestoreButton.Foreground = (Brush)App.Current.Resources["TitleBar.Button.Pressed.Foreground"];
                        }
                    }
                    break;
                case NativeHelpers.WM_NCLBUTTONUP:
                    if (NativeHelpers.IsSnapLayoutEnabled())
                    {
                        if (wParam.ToInt32() == NativeHelpers.HTMAXBUTTON)
                        {
                            // Apply default button style
                            maximizeRestoreButton.Background = (Brush)App.Current.Resources["TitleBar.Button.Background"];
                            maximizeRestoreButton.Foreground = (Brush)App.Current.Resources["TitleBar.Button.Foreground"];
                            // Maximize or restore the window
                            ToggleWindowState();
                        }
                    }
                    break;
            }
            return IntPtr.Zero;
        }

        private void OnMinimizeButtonClick(object sender, RoutedEventArgs e)
        {
            SystemCommands.MinimizeWindow(this);
        }

        private void OnMaximizeRestoreButtonClick(object sender, RoutedEventArgs e)
        {
            ToggleWindowState();
        }

        private void MaximizeRestoreButton_ToolTipOpening(object sender, ToolTipEventArgs e)
        {
            var key = WindowState == WindowState.Normal ? "WindowChrome.Maximise" : "WindowChrome.Restore";
            maximizeRestoreButton.ToolTip = _localizationManager.Get(key);
        }

        private void OnCloseButtonClick(object sender, RoutedEventArgs e)
        {
            SystemCommands.CloseWindow(this);
        }

        private void Icon_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && e.ChangedButton == MouseButton.Left)
                Close();
            else if (e.ChangedButton == MouseButton.Left || e.ChangedButton == MouseButton.Right)
                ShowSystemMenu(e.GetPosition(this));
        }

        public void ToggleWindowState()
        {
            if (WindowState == WindowState.Maximized)
                SystemCommands.RestoreWindow(this);
            else
                SystemCommands.MaximizeWindow(this);
        }

        public void ShowSystemMenu(Point point)
        {
            // Increment coordinates to allow double-click
            ++point.X;
            ++point.Y;
            if (WindowState == WindowState.Normal)
            {
                point.X += Left;
                point.Y += Top;
            }
            SystemCommands.ShowSystemMenu(this, point);
        }

        private static T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild)
                    return typedChild;

                var childOfChild = FindChild<T>(child);
                if (childOfChild != null)
                    return childOfChild;
            }
            return null;
        }
    }
}
