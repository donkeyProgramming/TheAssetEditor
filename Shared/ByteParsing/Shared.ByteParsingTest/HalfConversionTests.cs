using NUnit.Framework;
using Shared.ByteParsing;

namespace Shared.ByteParsingTest
{
    // Vertex positions and UVs are written with this, so its bits are the bytes in every saved model
    [TestFixture]
    public class HalfConversionTests
    {
        [TestCase(0f, 0x0000)]
        [TestCase(-0f, 0x8000)]
        [TestCase(1f, 0x3C00)]
        [TestCase(-2f, 0xC000)]
        [TestCase(0.7f, 0x3999, Description = "a cast to Half rounds this up to 399A")]
        [TestCase(65504f, 0x7BFF)]
        [TestCase(65520f, 0x7BFF, Description = "a cast to Half rounds this up to infinity")]
        [TestCase(65536f, 0x7C00)]
        [TestCase(float.NegativeInfinity, 0xFC00)]
        [TestCase(1e-7f, 0x0001, Description = "subnormal")]
        [TestCase(1e-8f, 0x0000)]
        public void ToBits_DropsTheExtraPrecision(float value, int expected)
        {
            Assert.That(HalfConversion.ToBits(value), Is.EqualTo((ushort)expected));
        }

        [Test]
        public void EveryHalf_SurvivesTheTripThroughFloat()
        {
            for (var bits = 0; bits <= ushort.MaxValue; bits++)
            {
                var half = BitConverter.UInt16BitsToHalf((ushort)bits);
                if (Half.IsNaN(half) == false)
                    Assert.That(HalfConversion.ToBits((float)half), Is.EqualTo((ushort)bits));
            }
        }
    }
}
