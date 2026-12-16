using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Shared.Ui.Common;

namespace Shared.UiTest.Common
{
    [Apartment(ApartmentState.STA)]
    public class CommitFocusedTextBoxTests
    {
        private class Model
        {
            public string Value { get; set; } = "old";
        }

        [Test]
        public void Text_typed_before_a_menu_opened_is_written()
        {
            var model = new Model();
            var textBox = new TextBox { DataContext = model };
            textBox.SetBinding(TextBox.TextProperty, new Binding(nameof(Model.Value)) { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
            var menuItem = new MenuItem { Header = "File", Items = { new MenuItem { Header = "Save" } } };
            var window = new Window { Content = new StackPanel { Children = { new Menu { Items = { menuItem } }, textBox } }, ShowInTaskbar = false, Left = -10000 };
            window.Show();
            textBox.Focus();

            textBox.Text = "new";
            menuItem.Focus();
            Assert.That(model.Value, Is.EqualTo("old"), "a menu doesn't take the focus from the field");

            WpfHelpers.CommitFocusedTextBox(window);
            Assert.That(model.Value, Is.EqualTo("new"));

            model.Value = "changed elsewhere";
            WpfHelpers.CommitFocusedTextBox(window);
            Assert.That(model.Value, Is.EqualTo("changed elsewhere"), "nothing was typed since");
            window.Close();
        }
    }
}
