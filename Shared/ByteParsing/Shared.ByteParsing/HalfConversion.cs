namespace Shared.ByteParsing
{
    /// <summary>
    /// Converts floats to the game files' 16-bit ones by dropping the extra mantissa bits. Casting to <see cref="Half"/>
    /// rounds to the nearest instead, which would give other bytes for many values, so every file written
    /// would differ from what AssetEditor has always written. This matches SharpDX's Half, which was used before, for
    /// every float. Reading needs nothing special: cast the Half to float.
    /// </summary>
    public static class HalfConversion
    {
        public static Half FromFloat(float value) => BitConverter.UInt16BitsToHalf(ToBits(value));

        public static ushort ToBits(float value)
        {
            var bits = BitConverter.SingleToUInt32Bits(value);
            var sign = (bits >> 16) & 0x8000;
            var exponent = (int)((bits >> 23) & 0xff) - 127;
            var mantissa = bits & 0x7fffff;

            var magnitude = exponent switch
            {
                128 => 0x7c00 + (mantissa >> 13), // infinity and NaN
                > 15 => 0x7c00u, // too large: infinity
                >= -14 => ((uint)(exponent + 15) << 10) + (mantissa >> 13),
                >= -24 => (0x400u >> (-exponent - 14)) + (mantissa >> (-exponent - 1)), // subnormal
                _ => 0u,
            };
            return (ushort)(sign | magnitude);
        }
    }
}
