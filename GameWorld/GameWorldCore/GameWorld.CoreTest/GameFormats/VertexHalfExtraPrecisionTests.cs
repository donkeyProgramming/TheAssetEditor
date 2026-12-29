using Microsoft.Xna.Framework;
using Shared.ByteParsing;
using Shared.GameFormats.RigidModel.Vertex;

namespace GameWorld.Core.Test.GameFormats;

// Saved v8 models hold these bytes, so the encoder must give exactly what trying every W one by one gives
public class VertexHalfExtraPrecisionTests
{
    [Test]
    public void MatchesTryingEveryW_ForPositions()
    {
        var random = new Random(12345);
        for (var i = 0; i < 20000; i++)
        {
            var scale = MathF.Pow(10, random.Next(-8, 6));
            float Next() => (random.NextSingle() * 2 - 1) * scale;
            AssertMatches(Next(), Next(), Next());
        }
    }

    [Test]
    public void MatchesTryingEveryW_ForAnyBits()
    {
        var random = new Random(999);
        float Next() => BitConverter.UInt32BitsToSingle((uint)random.NextInt64(1L << 32));
        for (var i = 0; i < 20000; i++)
            AssertMatches(Next(), Next(), Next());
    }

    [Test]
    public void MatchesTryingEveryW_ForEdgeValues()
    {
        float[] edges =
        [
            0, -0f, 1, -1, 0.5f, 1.999f, 2, 1023.5f, 1e-5f, -3e-6f, 5.96e-8f, 1e-38f, float.Epsilon,
            1 / 16384.0f, MathF.BitDecrement(1 / 16384.0f), 65504, MathF.BitDecrement(65504), 65520, 65536,
            -65504, -65520, -65536, -1e30f, float.MaxValue, float.MinValue, float.NaN, float.PositiveInfinity, float.NegativeInfinity,
        ];

        foreach (var x in edges)
            foreach (var y in edges)
                foreach (var z in new[] { 0, 0.001f, -7.5f, 1e-7f, 65504, float.NaN, float.NegativeInfinity })
                    AssertMatches(x, y, z);
    }

    static void AssertMatches(float x, float y, float z)
    {
        var expected = Encode(TryEveryW, x, y, z);
        var actual = Encode(VertexLoadHelper.ConvertertVertexToHalfExtraPrecision, x, y, z);
        if (actual != expected)
            Assert.Fail($"{x:R}, {y:R}, {z:R}: expected {expected}, got {actual}");
    }

    // As bits, as NaN and -0 don't compare as the bytes they're saved as. Null if the position is refused.
    static (ushort X, ushort Y, ushort Z, ushort W)? Encode(Func<Vector4, (Half X, Half Y, Half Z, Half W)> encoder, float x, float y, float z)
    {
        try
        {
            var encoded = encoder(new Vector4(x, y, z, 1));
            return (BitConverter.HalfToUInt16Bits(encoded.X), BitConverter.HalfToUInt16Bits(encoded.Y), BitConverter.HalfToUInt16Bits(encoded.Z), BitConverter.HalfToUInt16Bits(encoded.W));
        }
        catch (Exception)
        {
            return null;
        }
    }

    static (Half X, Half Y, Half Z, Half W) TryEveryW(Vector4 position)
    {
        if (position.X >= (float)Half.MaxValue || position.Y >= (float)Half.MaxValue || position.Z >= (float)Half.MaxValue)
            throw new Exception("Too large");
        if (float.IsInfinity(position.X) || float.IsInfinity(position.Y) || float.IsInfinity(position.Z))
            throw new Exception("Infinite");

        var bestW = 0.0f;
        var smallestError = float.MaxValue;
        for (var i = 0; i < 1024; i++)
        {
            var w = (float)(1.0 + i / 1024.0f);
            var error =
                Math.Abs(position.X - (float)HalfConversion.FromFloat(position.X / w) * w) +
                Math.Abs(position.Y - (float)HalfConversion.FromFloat(position.Y / w) * w) +
                Math.Abs(position.Z - (float)HalfConversion.FromFloat(position.Z / w) * w);
            if (error < smallestError)
            {
                smallestError = error;
                bestW = w;
            }
        }

        return (HalfConversion.FromFloat(position.X / bestW), HalfConversion.FromFloat(position.Y / bestW), HalfConversion.FromFloat(position.Z / bestW), HalfConversion.FromFloat(bestW));
    }
}
