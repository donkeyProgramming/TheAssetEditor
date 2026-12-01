using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Shared.Ui.Common
{
    /// <summary>
    /// For editors whose fields bind straight to file data with no change notification (data grids over plain
    /// objects): calls <c>maybeEdited</c> after anything in the view that can have changed a value - a field losing
    /// focus (a cell or text box writing its value), a button or check box click, a combo box or list selection.
    /// The call is posted at Background priority, after the binding has written, and several in one frame become
    /// one. The editor compares its data to decide whether anything changed, as SnapshotEditHistory does.
    /// </summary>
    public static class EditWatcher
    {
        public static void Attach(UIElement root, Action maybeEdited)
        {
            var pending = false;
            void Post()
            {
                if (pending)
                    return;
                pending = true;
                root.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                {
                    pending = false;
                    maybeEdited();
                });
            }

            root.AddHandler(UIElement.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, _) => Post()), true);
            root.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => Post()), true);
            root.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => Post()), true);
        }
    }
}
