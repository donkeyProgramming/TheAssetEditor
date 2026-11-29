using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using Shared.Ui.Common.Behaviors;

namespace Shared.UiTest.Common.Behaviors
{
    public class MouseMiddleClickTests
    {
        // A second handler made one middle-click on a tab close it twice, and the second close crashed (v0.79)
        [Test, Apartment(ApartmentState.STA)]
        public void ACommandThatGoesAwayAndComesBack_LeavesOneHandler()
        {
            var control = new ContentControl();
            var command = new RelayCommand(() => { });

            MouseMiddleClick.SetCommand(control, command);
            MouseMiddleClick.SetCommand(control, null!);
            MouseMiddleClick.SetCommand(control, command);

            Assert.That(MiddleClickHandlers(control), Is.EqualTo(1));
        }

        [Test, Apartment(ApartmentState.STA)]
        public void NoCommand_LeavesNoHandler()
        {
            var control = new ContentControl();
            MouseMiddleClick.SetCommand(control, new RelayCommand(() => { }));
            MouseMiddleClick.SetCommand(control, null!);

            Assert.That(MiddleClickHandlers(control), Is.EqualTo(0));
        }

        static int MiddleClickHandlers(UIElement element)
        {
            var store = typeof(UIElement).GetProperty("EventHandlersStore", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(element);
            if (store == null)
                return 0;
            var handlers = (RoutedEventHandlerInfo[]?)store.GetType().GetMethod("GetRoutedEventHandlers")!.Invoke(store, [UIElement.MouseDownEvent]);
            return handlers?.Count(x => x.Handler.Method.DeclaringType == typeof(MouseMiddleClick)) ?? 0;
        }
    }
}
