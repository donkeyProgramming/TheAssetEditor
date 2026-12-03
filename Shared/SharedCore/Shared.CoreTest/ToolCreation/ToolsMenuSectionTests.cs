using Shared.Core.ToolCreation;

namespace Shared.CoreTest.ToolCreation
{
    public class ToolsMenuSectionTests
    {
        [Test]
        public void Known_sections_keep_their_order_and_new_ones_follow_by_name()
        {
            var sections = new[] { "Zebra", ToolsMenuSection.Misc, "Effects", ToolsMenuSection.Top, ToolsMenuSection.Animation, ToolsMenuSection.Audio };

            var sorted = sections.OrderBy(x => x, ToolsMenuSection.Comparer).ToList();

            Assert.That(sorted, Is.EqualTo(new[] { ToolsMenuSection.Top, ToolsMenuSection.Audio, ToolsMenuSection.Animation, ToolsMenuSection.Misc, "Effects", "Zebra" }));
        }

        [TestCase("")]
        [TestCase(" ")]
        public void An_empty_section_is_refused(string section)
        {
            var editor = new EditorInfo(new EditorId("Test_Editor"), "Test", typeof(object), typeof(object));
            var builder = new EditorInfoBuilder(editor, new Microsoft.Extensions.DependencyInjection.ServiceCollection());

            Assert.Throws<ArgumentException>(() => builder.AddToToolsMenu(section));
        }
    }
}
