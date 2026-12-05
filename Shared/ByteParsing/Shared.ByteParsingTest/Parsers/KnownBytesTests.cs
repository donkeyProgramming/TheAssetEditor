using NUnit.Framework;
using Shared.ByteParsing.Parsers;

namespace Shared.ByteParsingTest.Parsers
{
    // The other parser tests round-trip through the same parser, so a parser that wrote the wrong byte order (or the
    // wrong format) and read it back the same way would pass them. These pin the bytes the game files hold:
    // little-endian integers, IEEE 754 floats and halves (SharpDX.Half).
    [TestFixture]
    public class KnownBytesTests
    {
        static void AssertBytes<T>(SpesificByteParser<T> parser, T value, byte[] expected)
        {
            Assert.That(parser.EncodeValue(value, out var encodeError), Is.EqualTo(expected), "encoding");
            Assert.That(encodeError, Is.Null);

            Assert.That(parser.TryDecodeValue(expected, 0, out var decoded, out var bytesRead, out var decodeError), Is.True, decodeError);
            Assert.That(decoded, Is.EqualTo(value), "decoding");
            Assert.That(bytesRead, Is.EqualTo(expected.Length));
        }

        [Test] public void Short() => AssertBytes(new ShortParser(), (short)-2, [0xFE, 0xFF]);
        [Test] public void UShort() => AssertBytes(new UShortParser(), (ushort)0x1234, [0x34, 0x12]);
        [Test] public void Int() => AssertBytes(new IntParser(), -2, [0xFE, 0xFF, 0xFF, 0xFF]);
        [Test] public void UInt() => AssertBytes(new UIntParser(), 0x12345678u, [0x78, 0x56, 0x34, 0x12]);
        [Test] public void Int64() => AssertBytes(new Int64Parser(), 0x0102030405060708L, [0x08, 0x07, 0x06, 0x05, 0x04, 0x03, 0x02, 0x01]);
        [Test] public void Single() => AssertBytes(new SingleParser(), 1.0f, [0x00, 0x00, 0x80, 0x3F]);
        [Test] public void Float16() => AssertBytes(new Float16Parser(), new SharpDX.Half(1.0f), [0x00, 0x3C]);
    }
}
