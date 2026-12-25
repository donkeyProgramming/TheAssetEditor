using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using Microsoft.Xna.Framework;

namespace Test.GameWorld.Core.Rendering.Materials.Capabilities.Utility
{
    [TestFixture]
    public class CompareHelperTests
    {
        [Test]
        public void CompareFloat_WithinTolerance_ReturnsTrue()
        {
            var a = 1.00f;
            var b = 1.00f + CompareHelper.FloatComparisonTolerance / 2;

            var result = CompareHelper.Compare(a, b, "float");
            Assert.That(result.Result, Is.True);
        }

        [Test]
        public void CompareFloat_OutsideTolerance_ReturnsFalse()
        {
            var a = 1.00f;
            var b = 1.00f + CompareHelper.FloatComparisonTolerance * 2;

            var result = CompareHelper.Compare(a, b, "float");
            Assert.That(result.Result, Is.False);
            Assert.That(result.Message, Does.StartWith("float - "));
        }

        [Test]
        public void CompareVector2_WithinTolerance_ReturnsTrue()
        {
            var a = new Vector2(1.0f, 2.0f);
            var b = new Vector2(1.0001f, 2.00015f);

            Assert.That(CompareHelper.Compare(a, b, "vec2").Result, Is.True);
        }

        [Test]
        public void CompareVector2_OutsideTolerance_ReturnsFalse()
        {
            var a = new Vector2(1.0f, 2.0f);
            var b = new Vector2(1.03f, 2.0f);

            Assert.That(CompareHelper.Compare(a, b, "vec2").Result, Is.False);
        }

        [Test]
        public void CompareVector3_WithinTolerance_ReturnsTrue()
        {
            var a = new Vector3(1.0f, 2.0f, 3.0f);
            var b = new Vector3(1.0001f, 2.0001f, 3.00019f);

            Assert.That(CompareHelper.Compare(a, b, "vec3").Result, Is.True);
        }

        [Test]
        public void CompareVector3_OutsideTolerance_ReturnsFalse()
        {
            var a = new Vector3(1.0f, 2.0f, 3.0f);
            var b = new Vector3(1.03f, 2.0f, 3.0f);

            Assert.That(CompareHelper.Compare(a, b, "vec3").Result, Is.False);
        }

        [Test]
        public void CompareVector4_WithinTolerance_ReturnsTrue()
        {
            var a = new Vector4(1.0f, 2.0f, 3.0f, 4.0f);
            var b = new Vector4(1.0001f, 2.0001f, 3.0001f, 4.00019f);

            Assert.That(CompareHelper.Compare(a, b, "vec4").Result, Is.True);
        }

        [Test]
        public void CompareVector4_OutsideTolerance_ReturnsFalse()
        {
            var a = new Vector4(1.0f, 2.0f, 3.0f, 4.0f);
            var b = new Vector4(1.03f, 2.0f, 3.0f, 4.0f);

            Assert.That(CompareHelper.Compare(a, b, "vec4").Result, Is.False);
        }

        [Test]
        public void CompareBool_And_Texture_UseTheValue()
        {
            Assert.That(CompareHelper.Compare(true, true, "bool").Result, Is.True);
            Assert.That(CompareHelper.Compare(true, false, "bool").Result, Is.False);

            var a = new TextureInput(Shared.GameFormats.RigidModel.Types.TextureType.Diffuse) { TexturePath = "a.dds" };
            var b = new TextureInput(Shared.GameFormats.RigidModel.Types.TextureType.Diffuse) { TexturePath = "a.dds" };
            Assert.That(CompareHelper.Compare(a, b, "texture").Result, Is.True);

            b.TexturePath = "b.dds";
            Assert.That(CompareHelper.Compare(a, b, "texture").Result, Is.False);
        }
    }
}
