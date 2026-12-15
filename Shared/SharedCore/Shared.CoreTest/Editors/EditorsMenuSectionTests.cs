using Shared.Core.Editors;

namespace Shared.CoreTest.Editors
{
    public class EditorsMenuSectionTests
    {
        [Test]
        public void Known_sections_keep_their_order_and_new_ones_follow_by_name()
        {
            var sections = new[] { "Zebra", EditorsMenuSection.Misc, "Effects", EditorsMenuSection.Top, EditorsMenuSection.Animation, EditorsMenuSection.Audio };

            var sorted = sections.OrderBy(x => x, EditorsMenuSection.Comparer).ToList();

            Assert.That(sorted, Is.EqualTo(new[] { EditorsMenuSection.Top, EditorsMenuSection.Audio, EditorsMenuSection.Animation, EditorsMenuSection.Misc, "Effects", "Zebra" }));
        }

        [TestCase("")]
        [TestCase(" ")]
        public void An_empty_section_is_refused(string section)
        {
            var editor = new EditorInfo(new EditorId("Test_Editor"), "Test", typeof(object), typeof(object));
            var builder = new EditorInfoBuilder(editor, new Microsoft.Extensions.DependencyInjection.ServiceCollection());

            Assert.Throws<ArgumentException>(() => builder.AddToEditorsMenu(section));
        }
    }
}
