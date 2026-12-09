using Editors.KitbasherEditor.Core.MenuBarViews;
using KitbasherEditor.ViewModels.MenuBarViews;
using Shared.Ui.Common.MenuSystem;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

namespace KitbasherEditor.Views
{
    /// <summary>
    /// Interaction logic for MenuBarView.xaml
    /// </summary>
    public partial class MenuBarView : UserControl
    {
        public static readonly DependencyProperty ViewportWidgetProperty = DependencyProperty.Register(
            nameof(ViewportWidget), typeof(FrameworkElement), typeof(MenuBarView));

        public FrameworkElement? ViewportWidget
        {
            get => (FrameworkElement?)GetValue(ViewportWidgetProperty);
            set => SetValue(ViewportWidgetProperty, value);
        }

        private Window? _parentWindow;
        private MenuBarKeyboardDispatcher? _dispatcher;

        public MenuBarView()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            _parentWindow = Window.GetWindow(this);
            _dispatcher = new MenuBarKeyboardDispatcher(
                () => IsVisible,
                () => DataContext as IKeyboardHandler,
                () => (DataContext as MenuBarViewModel)?.InteractionHost?.SuppressNativeToolHotkeys() == true);

            if (_parentWindow != null)
            {
                _parentWindow.KeyUp += HandleKeyUp;
                _parentWindow.KeyDown += HandleKeyDown;
            }
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
        {
            if (_parentWindow != null)
            {
                _parentWindow.KeyUp -= HandleKeyUp;
                _parentWindow.KeyDown -= HandleKeyDown;
                _parentWindow = null;
            }

            _dispatcher = null;
        }

        private void HandleKeyUp(object sender, KeyEventArgs e)
        {
            if (DataContext is MenuBarViewModel menu &&
                menu.InteractionHost?.DiscardOwnedKeyRelease(e.Key, e.SystemKey) == true)
                return;
            _dispatcher?.HandleKeyUp(e.Key, e.SystemKey, Keyboard.Modifiers, IsTextInputSource(e.OriginalSource));
        }

        private void HandleKeyDown(object sender, KeyEventArgs e)
        {
            if (!e.IsRepeat && DataContext is MenuBarViewModel menu)
                menu.InteractionHost?.ObserveNativeKeyDown(e.Key, e.SystemKey);
            _dispatcher?.HandleKeyDown(e.Key, e.SystemKey, Keyboard.Modifiers, IsTextInputSource(e.OriginalSource));
        }

        internal static bool IsTextInputSource(object? source)
        {
            for (var node = source as DependencyObject; node != null; node = GetInputParent(node))
            {
                if (node is TextBoxBase or PasswordBox or ComboBox { IsEditable: true })
                    return true;
            }

            return false;
        }

        private static DependencyObject? GetInputParent(DependencyObject node)
        {
            if (node is Visual visual && VisualTreeHelper.GetParent(visual) is { } parent)
                return parent;

            return node switch
            {
                FrameworkElement element => element.Parent ?? element.TemplatedParent,
                FrameworkContentElement content => content.Parent ?? ContentOperations.GetParent(content),
                _ => null,
            };
        }
    }
}
