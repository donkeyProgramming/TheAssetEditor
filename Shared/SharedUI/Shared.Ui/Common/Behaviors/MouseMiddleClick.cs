using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Shared.Ui.Common.Behaviors
{
    public class MouseMiddleClick
    {
        public static DependencyProperty CommandProperty =
            DependencyProperty.RegisterAttached("Command",
            typeof(ICommand),
            typeof(MouseMiddleClick),
            new UIPropertyMetadata(CommandChanged));

        public static DependencyProperty CommandParameterProperty =
            DependencyProperty.RegisterAttached("CommandParameter",
                                                typeof(object),
                                                typeof(MouseMiddleClick),
                                                new UIPropertyMetadata(null));

        public static void SetCommand(DependencyObject target, ICommand value)
        {
            target.SetValue(CommandProperty, value);
        }

        public static void SetCommandParameter(DependencyObject target, object value)
        {
            target.SetValue(CommandParameterProperty, value);
        }
        public static object GetCommandParameter(DependencyObject target)
        {
            return target.GetValue(CommandParameterProperty);
        }

        private static void CommandChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            if (target is not Control control)
                return;

            // Removed before adding, so a Command that goes null and comes back can't leave two handlers,
            // which made one middle-click close a tab twice
            control.MouseDown -= OnMouseDown;
            if (e.NewValue != null)
                control.MouseDown += OnMouseDown;
        }

        private static void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle || e.ButtonState != MouseButtonState.Pressed)
                return;
            if (sender is not Control control || control.GetValue(CommandProperty) is not ICommand command)
                return;

            command.Execute(control.GetValue(CommandParameterProperty));
            e.Handled = true;
        }
    }
}
