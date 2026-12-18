using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Shell;
using System.Windows.Threading;
using AssetEditor.ViewModels;
using Shared.Core.Editors;
using Shared.Ui.Common;

namespace AssetEditor.Views
{
    /// <summary>
    /// Interaction logic for MenuBarView.xaml
    /// </summary>
    public partial class MenuBarView : UserControl
    {
        private bool _pluginItemsAdded;
        private IReadOnlyList<Control> _focusedEditorItems = [];

        public MenuBarView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        // The menu bar's own items are in the XAML; the items plugins registered (MainMenuRegistry) are added here,
        // once, at the slot each known menu names.
        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_pluginItemsAdded || e.NewValue is not MainViewModel { MenuBar: { } menuBar })
                return;
            _pluginItemsAdded = true;

            InsertGroup(FileMenu, FileMenu.Items.IndexOf(FileMenuPluginItems) + 1, menuBar.GetPluginMenuItems(MainMenu.File), ruleAfter: true);
            InsertGroup(EditMenu, EditMenu.Items.Count, menuBar.GetPluginMenuItems(MainMenu.Edit), ruleBefore: true);
            InsertGroup(ReportsMenu, 0, menuBar.GetPluginMenuItems(MainMenu.Reports), ruleAfter: true);
            // A checkbox per plugin side panel, after the pack tree's own item
            var panelIndex = ViewMenu.Items.IndexOf(TogglePackFileExplorerItem) + 1;
            foreach (var panel in ((MainViewModel)e.NewValue).Panels)
            {
                var item = new MenuItem { Header = panel.Title, IsCheckable = true, DataContext = panel };
                item.SetBinding(MenuItem.IsCheckedProperty, new Binding(nameof(PluginPanelViewModel.IsVisible)) { Mode = BindingMode.TwoWay });
                ViewMenu.Items.Insert(panelIndex++, item);
            }

            InsertGroup(ViewMenu, ViewMenu.Items.Count, menuBar.GetPluginMenuItems(MainMenu.View), ruleBefore: true);
            InsertGroup(HelpMenu, HelpMenu.Items.Count, menuBar.GetPluginMenuItems(MainMenu.Help), ruleBefore: true);

            foreach (var (menu, title) in menuBar.GetPluginOnlyMenus())
            {
                var item = new MenuItem { Header = title, BorderThickness = DebugMenu.BorderThickness };
                WindowChrome.SetIsHitTestVisibleInChrome(item, true);
                InsertGroup(item, 0, menuBar.GetPluginMenuItems(menu));
                MainMenuBar.Items.Insert(MainMenuBar.Items.IndexOf(DebugMenu), item);
            }
        }

        private static IReadOnlyList<Control> InsertGroup(MenuItem menu, int index, IReadOnlyList<PluginMenuItemViewModel> items, bool ruleBefore = false, bool ruleAfter = false)
        {
            if (items.Count == 0)
                return [];

            var controls = new List<Control>();
            if (ruleBefore && menu.Items.Count != 0)
                controls.Add(new Separator());
            foreach (var item in items)
            {
                if (item.IsSeparator)
                {
                    controls.Add(new Separator());
                    continue;
                }

                controls.Add(new MenuItem
                {
                    Header = item.Header,
                    ToolTip = item.ToolTip,
                    Command = item.Command,
                    InputGestureText = item.ShortcutText ?? string.Empty
                });
            }
            if (ruleAfter)
                controls.Add(new Separator());

            foreach (var control in controls)
                menu.Items.Insert(index++, control);
            return controls;
        }

        private void FileMenu_SubmenuOpened(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource == FileMenu && DataContext is MainViewModel { MenuBar: { } menuBar })
            {
                WpfHelpers.CommitFocusedTextBox(Window.GetWindow(this));
                menuBar.UpdateSaveItems();
                menuBar.UpdateCloseEditorItem();
                UpdateAfterEdits(menuBar.UpdateSaveItems);
            }
        }

        private void EditMenu_SubmenuOpened(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel { MenuBar: { } menuBar })
            {
                WpfHelpers.CommitFocusedTextBox(Window.GetWindow(this));
                menuBar.UpdateEditItems();
                UpdateAfterEdits(menuBar.UpdateEditItems);
                RemoveFocusedEditorItems();
                _focusedEditorItems = InsertGroup(EditMenu, EditMenu.Items.IndexOf(DeleteItem) + 1, menuBar.GetFocusedEditorEditItems(), ruleBefore: true);
            }
        }

        // An editor with tables only sees a typed value after the menu has taken the focus, as EditWatcher does at Background
        private void UpdateAfterEdits(Action update) => Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, update);

        private void EditMenu_SubmenuClosed(object sender, RoutedEventArgs e) => RemoveFocusedEditorItems();

        private void RemoveFocusedEditorItems()
        {
            foreach (var item in _focusedEditorItems)
                EditMenu.Items.Remove(item);
            _focusedEditorItems = [];
        }

        // Same path as the title bar's close button, so the unsaved-changes prompt still runs.
        private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var window = Window.GetWindow(this);
            if (window != null)
                SystemCommands.CloseWindow(window);
        }
    }
}
