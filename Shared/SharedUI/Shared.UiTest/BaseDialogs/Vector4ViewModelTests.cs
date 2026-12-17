using Microsoft.Xna.Framework;
using Shared.Ui.BaseDialogs.MathViews;

namespace Shared.UiTest.BaseDialogs
{
    public class Vector4ViewModelTests
    {
        [Test]
        public void Setting_it_sets_all_four_values()
        {
            var vector = new Vector4ViewModel(Vector4.Zero);

            vector.Set(1, 2, 3, 4);

            Assert.That(vector.GetAsVector4(), Is.EqualTo(new Vector4(1, 2, 3, 4)));
        }
    }
}
