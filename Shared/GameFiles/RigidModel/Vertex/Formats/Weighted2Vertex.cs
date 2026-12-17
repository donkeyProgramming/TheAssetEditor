using Microsoft.Xna.Framework;
using Shared.ByteParsing;
using Shared.GameFormats.RigidModel.Transforms;

namespace Shared.GameFormats.RigidModel.Vertex.Formats
{
    public class Weighted2VertexCreator : IVertexCreator
    {
        public VertexFormat Type => VertexFormat.Weighted;
        public uint GetVertexSize(RmvVersionEnum rmvVersion)
        {
            return rmvVersion switch
            {
                RmvVersionEnum.RMV2_V8 => (uint)ByteHelper.GetSize<RmvWeighted2ColourVertex>(),
                RmvVersionEnum.RMV2_V9 => (uint)ByteHelper.GetSize<RmvWeighted2ColourVertex>(),
                _ => (uint)ByteHelper.GetSize<RmvWeighted2Vertex>(),
            };
        }
        public bool ForceComputeNormals => false;

        public CommonVertex[] ReadArray(RmvVersionEnum rmvVersion, byte[] buffer, int offset, int vertexSize, int vertexCount)
        {
            var output = new CommonVertex[vertexCount];

            switch (rmvVersion)
            {
                case RmvVersionEnum.RMV2_V8:
                case RmvVersionEnum.RMV2_V9:
                    {
                        var verts = ByteHelper.LoadArray<RmvWeighted2ColourVertex>(buffer, offset, vertexSize * vertexCount);
                        for (var i = 0; i < vertexCount; i++)
                            output[i] = RmvWeighted2ColourVertex.ToCommon(verts[i], rmvVersion);
                        break;
                    }
                default:
                    {
                        var verts = ByteHelper.LoadArray<RmvWeighted2Vertex>(buffer, offset, vertexSize * vertexCount);
                        for (var i = 0; i < vertexCount; i++)
                            output[i] = RmvWeighted2Vertex.ToCommon(verts[i], rmvVersion);
                        break;
                    }
            }

            return output;
        }

        public byte[] Write(RmvVersionEnum rmvVersion, CommonVertex vertex)
        {
            if (vertex.WeightCount != 2 || vertex.BoneIndex.Length != 2 || vertex.BoneWeight.Length != 2)
                throw new Exception($"Unexpected vertex weights for {Type}");

            switch (rmvVersion)
            {
                case RmvVersionEnum.RMV2_V8:
                case RmvVersionEnum.RMV2_V9:
                    {
                        var typedVert = RmvWeighted2ColourVertex.ToRmv(rmvVersion, vertex);
                        return ByteHelper.GetBytes(typedVert);
                    }
                default:
                    {
                        var typedOldVert = RmvWeighted2Vertex.ToRmv(rmvVersion, vertex);
                        return ByteHelper.GetBytes(typedOldVert);
                    }
            }
        }

        public struct RmvWeighted2ColourVertex
        {
            public HalfVector4 Position { get; set; }
            public ByteVector2 BoneIndex { get; set; }
            public ByteVector2 BoneWeight { get; set; }
            public ByteVector4 Normal { get; set; }
            public HalfVector2 Uv { get; set; }
            public ByteVector4 BiNormal { get; set; }
            public ByteVector4 Tangent { get; set; }
            public ByteVector4 Colour { get; set; }

            public static CommonVertex ToCommon(RmvWeighted2ColourVertex item, RmvVersionEnum rmvVersion)
            {
                return new CommonVertex()
                {
                    Position = VertexLoadHelper.CreatVector4HalfFloat2(item.Position.X, item.Position.Y, item.Position.Z, item.Position.W, rmvVersion),

                    Normal = VertexLoadHelper.CreatVector3_FromByte(item.Normal),
                    BiNormal = VertexLoadHelper.CreatVector3_FromByte(item.BiNormal),
                    Tangent = VertexLoadHelper.CreatVector3_FromByte(item.Tangent),
                    Uv = new Vector2((float)item.Uv.X, (float)item.Uv.Y),
                    Colour = VertexLoadHelper.CreateColourFromBytes(item.Colour.X, item.Colour.Y, item.Colour.Z, item.Colour.W),
                    RawPositionW = rmvVersion == RmvVersionEnum.RMV2_V9 ? item.Position.W : null,

                    BoneIndex = [item.BoneIndex.X, item.BoneIndex.Y],
                    BoneWeight = [item.BoneWeight.X / 255.0f, item.BoneWeight.Y / 255.0f],
                    WeightCount = 2
                };
            }

            public static RmvWeighted2ColourVertex ToRmv(RmvVersionEnum version, CommonVertex vertex)
            {
                return new RmvWeighted2ColourVertex()
                {
                    Position = VertexLoadHelper.CreatePositionForVersion(vertex.Position, version, isSkinned: true, vertex.RawPositionW),
                    BoneIndex = new ByteVector2()
                    {
                        X = vertex.BoneIndex[0],
                        Y = vertex.BoneIndex[1],
                    },
                    BoneWeight = new ByteVector2()
                    {
                        X = (byte)(vertex.BoneWeight[0] * 255),
                        Y = (byte)(vertex.BoneWeight[1] * 255),

                    },

                    Normal = VertexLoadHelper.CreateNormalVector3_v2(vertex.Normal),

                    Uv = new HalfVector2()
                    {
                        X = HalfConversion.FromFloat(vertex.Uv.X),
                        Y = HalfConversion.FromFloat(vertex.Uv.Y),
                    },

                    BiNormal = VertexLoadHelper.CreateNormalVector3_v2(vertex.BiNormal),
                    Tangent = VertexLoadHelper.CreateNormalVector3_v2(vertex.Tangent),
                    Colour = VertexLoadHelper.CreateColourBytes(vertex.Colour),
                };
            }
        }

        public struct RmvWeighted2Vertex
        {
            public HalfVector4 Position { get; set; }
            public ByteVector2 BoneIndex { get; set; }
            public ByteVector2 BoneWeight { get; set; }
            public ByteVector4 Normal { get; set; }
            public HalfVector2 Uv { get; set; }
            public ByteVector4 BiNormal { get; set; }
            public ByteVector4 Tangent { get; set; }

            public static CommonVertex ToCommon(RmvWeighted2Vertex item, RmvVersionEnum rmvVersion)
            {
                return new CommonVertex()
                {
                    Position = VertexLoadHelper.CreatVector4HalfFloat2(item.Position.X, item.Position.Y, item.Position.Z, item.Position.W, rmvVersion),

                    Normal = VertexLoadHelper.CreatVector3_FromByte(item.Normal),
                    BiNormal = VertexLoadHelper.CreatVector3_FromByte(item.BiNormal),
                    Tangent = VertexLoadHelper.CreatVector3_FromByte(item.Tangent),
                    Uv = new Vector2((float)item.Uv.X, (float)item.Uv.Y),
                    Colour = Vector4.Zero,

                    BoneIndex = [item.BoneIndex.X, item.BoneIndex.Y],
                    BoneWeight = [item.BoneWeight.X / 255.0f, item.BoneWeight.Y / 255.0f],
                    WeightCount = 2
                };
            }

            public static RmvWeighted2Vertex ToRmv(RmvVersionEnum version, CommonVertex vertex)
            {
                return new RmvWeighted2Vertex()
                {
                    Position = VertexLoadHelper.CreatePositionForVersion(vertex.Position, version, isSkinned: true),
                    BoneIndex = new ByteVector2()
                    {
                        X = vertex.BoneIndex[0],
                        Y = vertex.BoneIndex[1],
                    },
                    BoneWeight = new ByteVector2()
                    {
                        X = (byte)(vertex.BoneWeight[0] * 255),
                        Y = (byte)(vertex.BoneWeight[1] * 255),

                    },

                    Normal = VertexLoadHelper.CreateNormalVector3_v2(vertex.Normal),

                    Uv = new HalfVector2()
                    {
                        X = HalfConversion.FromFloat(vertex.Uv.X),
                        Y = HalfConversion.FromFloat(vertex.Uv.Y),
                    },

                    BiNormal = VertexLoadHelper.CreateNormalVector3_v2(vertex.BiNormal),
                    Tangent = VertexLoadHelper.CreateNormalVector3_v2(vertex.Tangent),
                };
            }



        }
    }
}
