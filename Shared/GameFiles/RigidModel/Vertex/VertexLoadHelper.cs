using System.Runtime.Intrinsics;
using Microsoft.Xna.Framework;
using Shared.ByteParsing;
using Shared.GameFormats.RigidModel.Transforms;
namespace Shared.GameFormats.RigidModel.Vertex
{
    public static class VertexLoadHelper
    {
        static public RmvVector4 CreatVector4HalfFloat(byte[] data)
        {
            ByteParsers.Float16.TryDecodeValue(data, 0, out var x, out _, out _);
            ByteParsers.Float16.TryDecodeValue(data, 2, out var y, out _, out _);
            ByteParsers.Float16.TryDecodeValue(data, 4, out var z, out _, out _);
            ByteParsers.Float16.TryDecodeValue(data, 6, out var w, out _, out _);

            if ((float)w != 0.0f)
            {
                x = HalfConversion.FromFloat((float)x * (float)w);
                y = HalfConversion.FromFloat((float)y * (float)w);
                z = HalfConversion.FromFloat((float)z * (float)w);
                w = Half.Zero;
            }

            return new RmvVector4()
            {
                X = (float)x,
                Y = (float)y,
                Z = (float)z,
                W = (float)w
            };
        }

        static public RmvVector4 CreatVector4HalfFloat(byte[] data, RmvVersionEnum rmvVersion)
        {
            ByteParsers.Float16.TryDecodeValue(data, 0, out var x, out _, out _);
            ByteParsers.Float16.TryDecodeValue(data, 2, out var y, out _, out _);
            ByteParsers.Float16.TryDecodeValue(data, 4, out var z, out _, out _);
            ByteParsers.Float16.TryDecodeValue(data, 6, out var w, out _, out _);

            if (rmvVersion == RmvVersionEnum.RMV2_V9)
                return new RmvVector4((float)x, (float)y, (float)z, 1);

            if ((float)w != 0.0f)
            {
                x = HalfConversion.FromFloat((float)x * (float)w);
                y = HalfConversion.FromFloat((float)y * (float)w);
                z = HalfConversion.FromFloat((float)z * (float)w);
                w = Half.Zero;
            }

            return new RmvVector4((float)x, (float)y, (float)z, (float)w);
        }

        static public Vector4 CreatVector4HalfFloat2(Half x, Half y, Half z, Half w)
        {
            if ((float)w != 0.0f)
            {
                x = HalfConversion.FromFloat((float)x * (float)w);
                y = HalfConversion.FromFloat((float)y * (float)w);
                z = HalfConversion.FromFloat((float)z * (float)w);
                w = Half.Zero;
            }

            return new Vector4()
            {
                X = (float)x,
                Y = (float)y,
                Z = (float)z,
                W = 1
            };
        }

        static public Vector4 CreatVector4HalfFloat2(Half x, Half y, Half z, Half w, RmvVersionEnum rmvVersion)
        {
            if (rmvVersion == RmvVersionEnum.RMV2_V9)
                return new Vector4((float)x, (float)y, (float)z, 1);

            return CreatVector4HalfFloat2(x, y, z, w);
        }

        static public RmvVector4 CreatVector4Float(byte[] data)
        {
            ByteParsers.Single.TryDecodeValue(data, 0, out var x, out _, out _);
            ByteParsers.Single.TryDecodeValue(data, 4, out var y, out _, out _);
            ByteParsers.Single.TryDecodeValue(data, 8, out var z, out _, out _);
            ByteParsers.Single.TryDecodeValue(data, 12, out var w, out _, out _);

            if (w > 0.0f)
            {
                x *= w;
                y *= w;
                z *= w;
                w = 0;
            }

            return new RmvVector4()
            {
                X = x,
                Y = y,
                Z = z,
                W = w
            };
        }


        static public RmvVector4 CreatVector4Byte(byte[] data)
        {
            var v = new RmvVector4()
            {
                X = ByteToNormal(data[0]),
                Y = ByteToNormal(data[1]),
                Z = ByteToNormal(data[2]),
                W = ByteToNormal(data[3])
            };

            if (v.W > 0.0f)
            {
                v.X *= v.W;
                v.Y *= v.W;
                v.Z *= v.W;
                v.W = 0;
            }

            return v;
        }


        static public Vector3 CreatVector3_FromByte(ByteVector4 vector)
        {
            var w = ByteToNormal(vector.W);
            var v = new Vector3()
            {
                X = ByteToNormal(vector.X),
                Y = ByteToNormal(vector.Y),
                Z = ByteToNormal(vector.Z),
               
            };

            if (w > 0.0f)
            {
                v.X *= w;
                v.Y *= w;
                v.Z *= w;
            }

            return v;
        }

        static public Vector4 CreatVector4_FromByte(ByteVector4 vector)
        {
  
            var v = new Vector4()
            {
                X = ByteToNormal(vector.X),
                Y = ByteToNormal(vector.Y),
                Z = ByteToNormal(vector.Z),
                W = ByteToNormal(vector.W)

            };

            if (v.W > 0.0f)
            {
                v.X *= v.W;
                v.Y *= v.W;
                v.Z *= v.W;
            }

            return v;
        }





        static public RmvVector2 CreatVector2HalfFloat(byte[] data)
        {
            ByteParsers.Float16.TryDecodeValue(data, 0, out var x, out _, out _);
            ByteParsers.Float16.TryDecodeValue(data, 2, out var y, out _, out _);
            return new RmvVector2()
            {
                X = (float)x,
                Y = (float)y
            };
        }






        static public float ByteToNormal(byte b)
        {
            return b / 255.0f * 2.0f - 1.0f;
        }

        static public byte NormalToByte(float f)
        {
            // var truncatedFloat = ((f * 255.0f) / 2.0f) + 1.0f;
            var truncatedFloat = (f + 1.0f) / 2.0f * 255.0f;
            return (byte)Math.Round(truncatedFloat);
        }
        public struct MyHalfVector4 { public Half X; public Half Y; public Half Z; public Half W; }

        // Every value of W the encoder can choose: 1 up to 2, in steps of a half-float's mantissa
        private static readonly float[] s_wCandidates = Enumerable.Range(0, 1024).Select(i => 1 + i / 1024.0f).ToArray();

        public static (Half X, Half Y, Half Z, Half W) ConvertertVertexToHalfExtraPrecision(Vector4 vertexOriginal)
        {
            if (!IsWithingFloat16Range(vertexOriginal))
                throw new Exception("Input vertex cannot be converted to float16");

            if (!IsResultValid(new Vector3(vertexOriginal.X, vertexOriginal.Y, vertexOriginal.Z)))
                throw new Exception("Result is out range for conversin to float16");

            var bestValueForW = FindBestW(vertexOriginal.X, vertexOriginal.Y, vertexOriginal.Z);

            // Normalize the original values by dividing by the BEST w
            var normalizedFinal = new Vector3()
            {
                X = vertexOriginal.X / bestValueForW,
                Y = vertexOriginal.Y / bestValueForW,
                Z = vertexOriginal.Z / bestValueForW
            };

            // Convert normalized values and W to half-float
            var outHalfVertex = new MyHalfVector4();
            outHalfVertex.X = HalfConversion.FromFloat(normalizedFinal.X);
            outHalfVertex.Y = HalfConversion.FromFloat(normalizedFinal.Y);
            outHalfVertex.Z = HalfConversion.FromFloat(normalizedFinal.Z);
            outHalfVertex.W = HalfConversion.FromFloat(bestValueForW);

            return (outHalfVertex.X, outHalfVertex.Y, outHalfVertex.Z, outHalfVertex.W);
        }

        // The W that gives the position back with the smallest error: the first of them if several tie, 0 if none has a
        // finite error. Tries eight candidates at a time.
        private static float FindBestW(float x, float y, float z)
        {
            var allX = Vector256.Create(x);
            var allY = Vector256.Create(y);
            var allZ = Vector256.Create(z);

            var smallestErrors = Vector256.Create(float.MaxValue);
            var bestWs = Vector256<float>.Zero;
            for (var i = 0; i < s_wCandidates.Length; i += Vector256<float>.Count)
            {
                var w = Vector256.Create(s_wCandidates, i);
                var error =
                    Vector256.Abs(allX - TruncateToHalf(allX / w) * w) +
                    Vector256.Abs(allY - TruncateToHalf(allY / w) * w) +
                    Vector256.Abs(allZ - TruncateToHalf(allZ / w) * w);

                var isBetter = Vector256.LessThan(error, smallestErrors);
                smallestErrors = Vector256.ConditionalSelect(isBetter, error, smallestErrors);
                bestWs = Vector256.ConditionalSelect(isBetter, w, bestWs);
            }

            // Each lane has the first best of its own candidates. The smallest W is the earliest candidate.
            var smallestError = float.MaxValue;
            var bestW = 0.0f;
            for (var lane = 0; lane < Vector256<float>.Count; lane++)
            {
                var error = smallestErrors[lane];
                if (error < smallestError || (error == smallestError && bestWs[lane] < bestW))
                {
                    smallestError = error;
                    bestW = bestWs[lane];
                }
            }

            return bestW;
        }

        // The same as (float)HalfConversion.FromFloat(value), for eight values at once
        private static Vector256<float> TruncateToHalf(Vector256<float> value)
        {
            const float smallestNormalHalf = 1 / 16384.0f; // 2^-14
            const float subnormalHalfStep = 1 / 16777216.0f; // 2^-24
            const float firstTooLargeForHalf = 65536;

            var magnitude = Vector256.Abs(value);
            var sign = value ^ magnitude;

            var normal = (magnitude.AsUInt32() & Vector256.Create(0xffffe000u)).AsSingle();
            var subnormal = Vector256.Floor(magnitude / subnormalHalfStep) * subnormalHalfStep;

            var result = Vector256.ConditionalSelect(Vector256.LessThan(magnitude, Vector256.Create(smallestNormalHalf)), subnormal, normal);
            result = Vector256.ConditionalSelect(Vector256.GreaterThanOrEqual(magnitude, Vector256.Create(firstTooLargeForHalf)), Vector256.Create(float.PositiveInfinity), result);
            return result | sign;
        }

        private static bool IsResultValid(Vector3 input)
        {
            if (
                (Math.Abs(input.X) == float.NaN || Math.Abs(input.X) == float.PositiveInfinity) ||
                (Math.Abs(input.Y) == float.NaN || Math.Abs(input.Y) == float.PositiveInfinity) ||
                (Math.Abs(input.Z) == float.NaN || Math.Abs(input.Z) == float.PositiveInfinity))
            {
                return false;
            }

            return true;
        }

        private static bool IsWithingFloat16Range(Vector4 vertexOriginal)
        {
            if (vertexOriginal.X >= (float)Half.MaxValue || vertexOriginal.Y >= (float)Half.MaxValue || vertexOriginal.Z >= (float)Half.MaxValue)
            {
                return false;
            }

            return true;
        }

        static public byte[] CreatePositionVector4(Microsoft.Xna.Framework.Vector4 vector)
        {
            var output = new byte[8];
            ushort[] halfs = { HalfConversion.ToBits(vector.X), HalfConversion.ToBits(vector.Y), HalfConversion.ToBits(vector.Z), HalfConversion.ToBits(vector.W) };
            for (var i = 0; i < 4; i++)
            {
                var bytes = BitConverter.GetBytes(halfs[i]);
                output[i * 2] = bytes[0];
                output[i * 2 + 1] = bytes[1];
            }

            return output;
        }

        static public byte[] CreatePositionVector4ExtraPrecision(Microsoft.Xna.Framework.Vector4 vector)
        {
            var output = new byte[8];

            var v = ConvertertVertexToHalfExtraPrecision(vector);            
            ushort[] halfs = { BitConverter.HalfToUInt16Bits(v.X), BitConverter.HalfToUInt16Bits(v.Y), BitConverter.HalfToUInt16Bits(v.Z), BitConverter.HalfToUInt16Bits(v.W) };

            for (var i = 0; i < 4; i++)
            {
                var bytes = BitConverter.GetBytes(halfs[i]);
                output[i * 2] = bytes[0];
                output[i * 2 + 1] = bytes[1];
            }

            return output;
        }

        static public HalfVector4 CreatePositionVector4ExtraPrecision_v2(Microsoft.Xna.Framework.Vector4 vector)
        {
            var v = ConvertertVertexToHalfExtraPrecision(vector);
            return new HalfVector4()
            {
                X = v.X,
                Y = v.Y,
                Z = v.Z,
                W = v.W,
            };
        }

        /// <summary>
        /// Encodes a half4 position as CA does. V8 uses W for extra precision; V9 uses direct XYZ in weighted and static vertices.
        /// Before v8, W is 1 on static and 0 on skinned vertices; a mesh written with the trick rendered
        /// scrambled in game (Attila). See rmv2_anim_blender_import_export, docs/FORMATS.md "Vertex layouts".
        /// </summary>
        // The 0.80 signature. Plugins built against it, such as AssetEditorMCP 2.0.1, call this one by its exact
        // parameters, so it stays rather than relying on rawV9W's default, which only works for code built from source.
        static public HalfVector4 CreatePositionForVersion(Vector4 position, RmvVersionEnum rmvVersion, bool isSkinned) =>
            CreatePositionForVersion(position, rmvVersion, isSkinned, null);

        static public HalfVector4 CreatePositionForVersion(Vector4 position, RmvVersionEnum rmvVersion, bool isSkinned, Half? rawV9W)
        {
            return rmvVersion switch
            {
                RmvVersionEnum.RMV2_V8 => CreatePositionVector4ExtraPrecision_v2(position),
                RmvVersionEnum.RMV2_V9 => new HalfVector4()
                {
                    X = HalfConversion.FromFloat(position.X),
                    Y = HalfConversion.FromFloat(position.Y),
                    Z = HalfConversion.FromFloat(position.Z),
                    W = rawV9W ?? HalfConversion.FromFloat(isSkinned ? 0 : 1),
                },
                _ => new HalfVector4()
                {
                    X = HalfConversion.FromFloat(position.X),
                    Y = HalfConversion.FromFloat(position.Y),
                    Z = HalfConversion.FromFloat(position.Z),
                    W = HalfConversion.FromFloat(isSkinned ? 0 : 1),
                },
            };
        }

        /// <summary>Vertex colour is four unorm bytes (byte / 255), not packed like a normal.</summary>
        static public Vector4 CreateColourFromBytes(byte r, byte g, byte b, byte a) => new(r / 255.0f, g / 255.0f, b / 255.0f, a / 255.0f);

        static public Vector4 CreateColourFromBytes(byte[] rgba) => CreateColourFromBytes(rgba[0], rgba[1], rgba[2], rgba[3]);

        static public ByteVector4 CreateColourBytes(Vector4 colour)
        {
            static byte ToByte(float value) => (byte)Math.Clamp(Math.Round(value * 255.0f), 0, 255);
            return new ByteVector4() { X = ToByte(colour.X), Y = ToByte(colour.Y), Z = ToByte(colour.Z), W = ToByte(colour.W) };
        }

        static public byte[] CreatePositionVector2(Microsoft.Xna.Framework.Vector2 vector)
        {
            var output = new byte[4];
            ushort[] halfs = { HalfConversion.ToBits(vector.X), HalfConversion.ToBits(vector.Y) };
            for (var i = 0; i < 2; i++)
            {
                var bytes = BitConverter.GetBytes(halfs[i]);
                output[i * 2] = bytes[0];
                output[i * 2 + 1] = bytes[1];
            }

            return output;
        }

        static public byte[] CreateNormalVector3(Microsoft.Xna.Framework.Vector3 vector)
        {
            var output = new byte[4];
            output[0] = NormalToByte(vector.X);
            output[1] = NormalToByte(vector.Y);
            output[2] = NormalToByte(vector.Z);
            output[3] = NormalToByte(-1);
            return output;
        }

        static public ByteVector4 CreateNormalVector3_v2(Microsoft.Xna.Framework.Vector3 vector)
        {
            return new ByteVector4()
            {
                X = NormalToByte(vector.X),
                Y = NormalToByte(vector.Y),
                Z = NormalToByte(vector.Z),
                W = NormalToByte(-1),
            };
        }


        static public byte[] Create4BytesFromVector4(Microsoft.Xna.Framework.Vector4 vector)
        {
            var output = new byte[4];
            output[0] = NormalToByte(vector.X);
            output[1] = NormalToByte(vector.Y);
            output[2] = NormalToByte(vector.Z);
            output[3] = NormalToByte(vector.W);
            return output;            
        }

        static public ByteVector4 Create4BytesFromVector4_v2(Microsoft.Xna.Framework.Vector4 vector)
        {
            return new ByteVector4()
            {
                X = NormalToByte(vector.X),
                Y = NormalToByte(vector.Y),
                Z = NormalToByte(vector.Z),
                W = NormalToByte(vector.W),
            };
        }
    }
}
