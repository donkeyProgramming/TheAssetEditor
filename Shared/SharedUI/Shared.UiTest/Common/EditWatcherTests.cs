using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Shared.Ui.Common;

namespace Shared.UiTest.Common
{
    [Apartment(ApartmentState.STA)]
    public class EditWatcherTests
    {
        class Row
        {
            public string Value { get; set; } = "old";
        }

        static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

        // Moves real keyboard focus, which a locked or non-interactive session refuses; the test is then inconclusive, not failed.
        // Faking the focus events instead would fake the ordering (binding writes, then the report) this test is about
        [Test, Category("InteractiveDesktop")]
        public void A_field_losing_focus_is_reported_after_its_value_is_written()
        {
            var row = new Row();
            var field = new TextBox { DataContext = row };
            field.SetBinding(TextBox.TextProperty, new Binding(nameof(Row.Value)) { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
            var other = new Button();
            var root = new StackPanel { Children = { field, other } };
            var window = new Window { Left = -10000, Top = -10000, Width = 300, Height = 200, Content = root };

            var seen = new List<string>();
            EditWatcher.Attach(root, () => seen.Add(row.Value));
            window.Show();
            try
            {
                Pump();
                Keyboard.Focus(field);
                Pump();
                Assume.That(field.IsKeyboardFocused, Is.True, "keyboard focus can't be moved in this session");
                seen.Clear();

                field.Text = "new";
                Keyboard.Focus(other);
                Pump();
                Assume.That(other.IsKeyboardFocused, Is.True, "keyboard focus can't be moved in this session");

                Assert.That(seen, Is.EqualTo(new[] { "new" }), "one call, after the binding wrote the value");
            }
            finally
            {
                window.Close();
            }
        }

        [Test]
        public void A_click_is_reported()
        {
            var button = new Button();
            var root = new StackPanel { Children = { button } };
            var window = new Window { Left = -10000, Top = -10000, Width = 300, Height = 200, Content = root };
            var calls = 0;
            EditWatcher.Attach(root, () => calls++);
            window.Show();
            try
            {
                Pump();
                calls = 0;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                Assert.That(calls, Is.EqualTo(1));
            }
            finally
            {
                window.Close();
            }
        }
    }
}
