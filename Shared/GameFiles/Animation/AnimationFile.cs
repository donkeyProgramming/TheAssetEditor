using System.Diagnostics;
using System.Text;
using Shared.ByteParsing;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel.Transforms;

namespace Shared.GameFormats.Animation
{
    [DebuggerDisplay("AnimationFile - {Header.SkeletonName}[{DynamicFrames.Count}]")]
    public class AnimationFile
    {
        public const int InvalidBoneIndex = -1;
        public const int BoneIndexNoParent = InvalidBoneIndex;

        #region Sub classes
        public class BoneInfo
        {
            public string Name { get; set; }
            public int Id { get; set; }
            public int ParentId { get; set; }
        }

        public class Frame
        {
            public List<RmvVector3> Transforms { get; set; } = new List<RmvVector3>();
            public List<RmvVector4> Quaternion { get; set; } = new List<RmvVector4>();

            // Version 8 only: the bytes each ranged channel was read from, null where unranged. Near an extreme range
            // several bytes decode to the same float, so the writer reuses the original while it still decodes to the value.
            internal List<sbyte[]?>? V8TranslationBytes { get; set; }
            internal List<sbyte[]?>? V8QuaternionBytes { get; set; }
        }

        public class AnimationHeader
        {
            public uint Version { get; set; }
            public uint Unknown0_alwaysOne { get; set; } = 1;
            public float FrameRate { get; set; } = 20;
            public string SkeletonName { get; set; }
            public uint FlagCount { get; set; } = 0;
            public List<string> FlagVariables { get; set; } = new List<string>();
            public float AnimationTotalPlayTimeInSec { get; set; }
            public uint UnknownValue_v8 { get; set; } = 6;   // 6 in every standard vanilla v8 file

            // ION/FruitOfTheDragon animation layout: an alternate version-8 body with a legacy mapping/frame section.
            public bool IsIonLegacyLayout { get; set; }
            public byte[] IonExtendedHeaderData { get; set; } = [];
            public float IonUnknownValue { get; set; }
            public byte[] IonTrailingData { get; set; } = [];
            public bool IonHasExplicitDynamicCounts { get; set; }
        }

        public enum AnimationBoneMappingType
        {
            Dynamic = 0,
            Static,
            None
        }

        public class AnimationBoneMapping
        {
            int _value;
            public AnimationBoneMapping(int gameFormatValue)
            {
                _value = gameFormatValue;
            }

            public bool HasValue { get { return _value != -1; } }

            public AnimationBoneMappingType MappingType
            {
                get
                {
                    if (IsStatic)
                        return AnimationBoneMappingType.Static;
                    else if (IsDynamic)
                        return AnimationBoneMappingType.Dynamic;
                    return AnimationBoneMappingType.None;
                }
            }

            public AnimationBoneMapping Clone() => new AnimationBoneMapping(_value);

            public bool IsStatic { get { return _value > 9999 && HasValue; } }
            public bool IsDynamic { get { return !IsStatic && HasValue; } }
            public int Id
            {
                get
                {
                    if (IsStatic)
                        return _value - 10000;
                    else
                        return _value;
                }
            }

            public int FileWriteValue { get { return _value; } }

            public override string ToString()
            {
                var outputStr = $"{MappingType}";
                if (MappingType != AnimationBoneMappingType.None)
                    outputStr += $" - {Id}";
                return outputStr;
            }
        }

        public class AnimationPart
        {
            public Frame StaticFrame { get; set; } = null;
            public List<Frame> DynamicFrames = new List<Frame>();
            public List<AnimationBoneMapping> RotationMappings { get; set; } = new List<AnimationBoneMapping>();
            public List<AnimationBoneMapping> TranslationMappings { get; set; } = new List<AnimationBoneMapping>();

            // The frame count stored for a part with no dynamic frames: round(duration * frameRate) + 1, not always 3
            public int? DeclaredFrameCount { get; set; }

            // Version 8 only: the file's channel packing, so the part saves back as read. Null writes it uncompressed.
            public AnimationV8OptimizationData? V8Packing { get; set; }
        }

        public class AnimationV8OptimizationData
        {
            public uint BoneCount { get; private set; }
            public sbyte[] TranslationBitRate { get; set; }
            public sbyte[] RotationBitRate { get; set; }

            // Decoded as Max + (byte / 127) * Min: Min is the half-width, Max the midpoint. CA's tables can run past
            // the last ranged bone, so they are kept whole.
            public (RmvVector3 Min, RmvVector3 Max)[] Range_map_translations { get; set; } = [];
            public (RmvVector4 Min, RmvVector4 Max)[] Range_map_quaternion { get; set; } = [];

            public AnimationV8OptimizationData(uint boneCount)
            {
                BoneCount = boneCount;
                TranslationBitRate = new sbyte[BoneCount];
                RotationBitRate = new sbyte[BoneCount];
            }
        }

        #endregion

        public AnimationHeader Header { get; set; } = new AnimationHeader();
        public BoneInfo[] Bones;
        public List<AnimationPart> AnimationParts { get; set; } = new List<AnimationPart>();

        public static AnimationHeader GetAnimationHeader(PackFile file)
        {
            var data = file.DataSource.PeekData(100);
            try
            {
                return GetAnimationHeader(new ByteChunk(data));
            }
            catch (Exception e)
            {
                var logger = Logging.Create<AnimationFile>();
                logger.Here().Information($"Loading animation failed: {file} Size:{data.Length} Error:\n{e}");
                throw;
            }
        }

       public static string GetAnimationName(byte[] animationFileByteBuffer)
       {
            var offsetToName = 12;
            var stringLenth = BitConverter.ToInt16(animationFileByteBuffer, offsetToName);
            return Encoding.UTF8.GetString(animationFileByteBuffer, 12+2, stringLenth);
        }

        public static AnimationHeader GetAnimationHeader(ByteChunk chunk)
        {
            if (chunk.BytesLeft == 0)
                throw new Exception("Trying to load animation header with no data, chunk size = 0");

            var header = new AnimationHeader();
            header.Version = chunk.ReadUInt32();
            header.Unknown0_alwaysOne = chunk.ReadUInt32();        // Some type of type?
            header.FrameRate = chunk.ReadSingle();
            header.SkeletonName = chunk.ReadString();

            if (header.Version > 6)
            {
                header.FlagCount = chunk.ReadUInt32();
                for (var i = 0; i < header.FlagCount; i++)
                    header.FlagVariables.Add(chunk.ReadString());
            }

            header.AnimationTotalPlayTimeInSec = chunk.ReadSingle();

            var isSupportedAnimationFile = header.Version == 4 || header.Version == 5 || header.Version == 6 || header.Version == 7 || header.Version == 8;
            if (!isSupportedAnimationFile)
                throw new Exception($"Unsuported animation format: {header.Version}");

            return header;
        }

        public static AnimationFile Create(PackFile file)
        {
            var logger = Logging.Create<AnimationFile>();
            var data = file.DataSource.ReadData();
            logger.Here().Information($"Loading animation: {file?.Name} Size:{data.Length}");
            return Create(new ByteChunk(data));
        }

        public static AnimationFile Create(ByteChunk chunk)
        {
            if (chunk.BytesLeft == 0)
                throw new Exception("Trying to load animation with no data, chunk size = 0");

            var output = new AnimationFile();
            chunk.Reset();
            output.Header = GetAnimationHeader(chunk);

            if (TryLoadIonLegacyLayout(output.Header, chunk, out var ionBones, out var ionParts))
            {
                output.Bones = ionBones;
                output.AnimationParts = ionParts;
            }
            else
            {
                var boneCount = chunk.ReadUInt32();
                output.Bones = new BoneInfo[boneCount];
                for (var i = 0; i < boneCount; i++)
                {
                    var boneNameSize = chunk.ReadShort();
                    output.Bones[i] = new BoneInfo()
                    {
                        Name = chunk.ReadFixedLength(boneNameSize),
                        ParentId = chunk.ReadInt32(),
                        Id = i
                    };
                }

                if (output.Header.Version == 8)
                {
                    output.Header.UnknownValue_v8 = chunk.ReadUInt32();
                    output.AnimationParts = LoadAnimationParts_v8(chunk, boneCount);
                }
                else
                {
                    output.AnimationParts = LoadAnimationParts_Default(chunk, boneCount, output.Header.Version);
                }
            }

            if (chunk.BytesLeft != 0)
                throw new Exception($"{chunk.BytesLeft} bytes left in animation");

            return output;
        }


        static List<AnimationPart> LoadAnimationParts_Default(ByteChunk chunk, uint boneCount, uint animationVersion)
        {
            var animPart = new AnimationPart();

            for (var i = 0; i < boneCount; i++)
            {
                var mappingValue = chunk.ReadInt32();
                animPart.TranslationMappings.Add(new AnimationBoneMapping(mappingValue));
            }

            for (var i = 0; i < boneCount; i++)
            {
                var mappingValue = chunk.ReadInt32();
                animPart.RotationMappings.Add(new AnimationBoneMapping(mappingValue));
            }

            // A single static frame - Can be inverse, a pose or empty. Not sure? Hand animations are stored here
            if (animationVersion == 7)
            {
                var staticPosCount = chunk.ReadUInt32();
                var staticRotCount = chunk.ReadUInt32();
                if (staticPosCount != 0 || staticRotCount != 0)
                    animPart.StaticFrame = ReadFrame(chunk, staticPosCount, staticRotCount);
            }

            // Animation Data
            var animPosCount = chunk.ReadInt32();
            var animRotCount = chunk.ReadInt32();
            var frameCount = chunk.ReadInt32();

            if (animPosCount == 0 && animRotCount == 0)
                animPart.DeclaredFrameCount = frameCount;
            else
            {
                for (var i = 0; i < frameCount; i++)
                {
                    var frame = ReadFrame(chunk, (uint)animPosCount, (uint)animRotCount);
                    animPart.DynamicFrames.Add(frame);
                }
            }

            return new List<AnimationPart>() { animPart };
        }

        static List<AnimationPart> LoadAnimationParts_v8(ByteChunk chunk, uint boneCount)
        {
            var output = new List<AnimationPart>();

            var animationParts = chunk.ReadUInt32();

            for (var animationPartIndex = 0; animationPartIndex < animationParts; animationPartIndex++)
            {
                var animationPart = new AnimationPart();

                var optimizationData = new AnimationV8OptimizationData(boneCount);
                var translationCounter = 0;
                var translationCounterStatic = 0;
                for (var i = 0; i < boneCount; i++)
                {
                    optimizationData.TranslationBitRate[i] = (sbyte)chunk.ReadByte();
                    var value = -1;
                    if (optimizationData.TranslationBitRate[i] < 0)
                        value = 10000 + translationCounterStatic++;
                    else if (optimizationData.TranslationBitRate[i] > 0)
                        value = translationCounter++;

                    animationPart.TranslationMappings.Add(new AnimationBoneMapping(value));
                }

                var roationCounter = 0;
                var roationCounterStatic = 0;
                for (var i = 0; i < boneCount; i++)
                {
                    optimizationData.RotationBitRate[i] = (sbyte)chunk.ReadByte();
                    var value = -1;
                    if (optimizationData.RotationBitRate[i] < 0)
                        value = 10000 + roationCounterStatic++;
                    else if (optimizationData.RotationBitRate[i] > 0)
                        value = roationCounter++;

                    animationPart.RotationMappings.Add(new AnimationBoneMapping(value));
                }

                var range_map_translation_length = chunk.ReadUInt32();
                var range_map_quaterion_length = chunk.ReadUInt32();
                optimizationData.Range_map_translations = new (RmvVector3 Min, RmvVector3 Max)[range_map_translation_length];
                optimizationData.Range_map_quaternion = new (RmvVector4 Min, RmvVector4 Max)[range_map_quaterion_length];

                for (var i = 0; i < range_map_translation_length; i++)
                {
                    optimizationData.Range_map_translations[i].Min = new RmvVector3(chunk.ReadSingle(), chunk.ReadSingle(), chunk.ReadSingle());
                    optimizationData.Range_map_translations[i].Max = new RmvVector3(chunk.ReadSingle(), chunk.ReadSingle(), chunk.ReadSingle());
                }

                for (var i = 0; i < range_map_quaterion_length; i++)
                {
                    optimizationData.Range_map_quaternion[i].Min = new RmvVector4(chunk.ReadSingle(), chunk.ReadSingle(), chunk.ReadSingle(), chunk.ReadSingle());
                    optimizationData.Range_map_quaternion[i].Max = new RmvVector4(chunk.ReadSingle(), chunk.ReadSingle(), chunk.ReadSingle(), chunk.ReadSingle());
                }

                // Load static frame
                var const_track_tranlations_count = chunk.ReadUInt32();
                var const_track_quaternions_count = chunk.ReadUInt32();
                if (const_track_tranlations_count != 0 || const_track_quaternions_count != 0)
                    animationPart.StaticFrame = ReadFrameV8(chunk, const_track_tranlations_count, const_track_quaternions_count, false, optimizationData);

                var frame_tracks_tranlations_count = chunk.ReadUInt32();
                var frame_tracks_quaternions_count = chunk.ReadUInt32();
                var frame_count = chunk.ReadUInt32();

                animationPart.V8Packing = optimizationData;
                if (frame_tracks_tranlations_count == 0 && frame_tracks_quaternions_count == 0)
                    animationPart.DeclaredFrameCount = (int)frame_count;
                else
                {
                    for (var frameIndex = 0; frameIndex < frame_count; frameIndex++)
                    {
                        var frame = ReadFrameV8(chunk, frame_tracks_tranlations_count, frame_tracks_quaternions_count, true, optimizationData);
                        animationPart.DynamicFrames.Add(frame);
                    }
                }

                output.Add(animationPart);
            }

            return output;
        }


        static Frame ReadFrameV8(ByteChunk chunk, uint positions, uint rotations, bool isDynamic, AnimationV8OptimizationData optimizationData)
        {
            var frame = new Frame { V8TranslationBytes = [], V8QuaternionBytes = [] };
            for (var i = 0; i < optimizationData.BoneCount; i++)
            {
                var bitRate = isDynamic ? optimizationData.TranslationBitRate[i] : -optimizationData.TranslationBitRate[i];
                switch (bitRate)
                {
                    case 12:
                        var vector = new RmvVector3(chunk.ReadSingle(), chunk.ReadSingle(), chunk.ReadSingle());
                        frame.Transforms.Add(vector);
                        frame.V8TranslationBytes.Add(null);
                        break;

                    case 3:
                        var d0 = chunk.ReadSBytes(3);
                        var vecto2r = AnimationFileLoadHelpers.Decode_translation_24_888_ranged(d0, optimizationData, i);
                        frame.Transforms.Add(vecto2r);
                        frame.V8TranslationBytes.Add(d0);
                        break;

                    case 0:
                    case -12:
                    case -3:
                        break;

                    default:
                        throw new Exception("Unknown bit optimization");
                }
            }

            for (var i = 0; i < optimizationData.BoneCount; i++)
            {
                var bitRate = isDynamic ? optimizationData.RotationBitRate[i] : -optimizationData.RotationBitRate[i];
                switch (bitRate)
                {
                    case 8:
                        var maxValue = 1.0f / short.MaxValue;
                        var quat = new short[4] { chunk.ReadShort(), chunk.ReadShort(), chunk.ReadShort(), chunk.ReadShort() };

                        var quaternion = new RmvVector4(quat[0] * maxValue, quat[1] * maxValue, quat[2] * maxValue, quat[3] * maxValue);
                        frame.Quaternion.Add(quaternion);
                        frame.V8QuaternionBytes.Add(null);
                        break;

                    case 4:
                        var d0 = chunk.ReadSBytes(4);
                        var q = AnimationFileLoadHelpers.Decode_quaternion_32_s8888_ranged(d0, optimizationData, i);
                        frame.Quaternion.Add(q);
                        frame.V8QuaternionBytes.Add(d0);
                        break;

                    case 0:
                    case -8:
                    case -4:
                        break;

                    default:
                        throw new Exception("Unknown bit optimization");
                }
            }
            return frame;
        }

        static byte[] ConvertToBytesInvernal(AnimationFile input)
        {
            if (input.Header.Version != 8 && input.AnimationParts.Count != 1)
                throw new Exception("Animations before version 8 must contain exactly one part.");

            using var memoryStream = new MemoryStream();
            using var writer = new BinaryWriter(memoryStream);

            // Header
            writer.Write(input.Header.Version);
            writer.Write(input.Header.Unknown0_alwaysOne);
            writer.Write(input.Header.FrameRate);
            writer.Write((short)input.Header.SkeletonName.Length);
            for (var i = 0; i < input.Header.SkeletonName.Length; i++)
                writer.Write(input.Header.SkeletonName[i]);

            // Flags exist from v7 on, same as GetAnimationHeader reads them
            if (input.Header.Version > 6)
            {
                writer.Write((uint)input.Header.FlagVariables.Count);
                foreach (var flag in input.Header.FlagVariables)
                    writer.Write(ByteParsers.String.WriteCaString(flag));
            }

            writer.Write(input.Header.AnimationTotalPlayTimeInSec);

            //Body - Bones
            if (input.Header.IsIonLegacyLayout)
            {
                if (input.Header.IonExtendedHeaderData.Length == 0)
                    throw new InvalidDataException("ION legacy animation requires an extended header block");

                writer.Write(input.Header.IonExtendedHeaderData);
                writer.Write((uint)input.Bones.Length);
                foreach (var bone in input.Bones)
                {
                    writer.Write((short)bone.Name.Length);
                    foreach (var character in bone.Name)
                        writer.Write(character);
                    writer.Write(bone.ParentId);
                }

                if (input.AnimationParts.Count != 1)
                    throw new InvalidDataException("ION legacy animation must contain exactly one animation part");

                var part = input.AnimationParts[0];
                if (part.TranslationMappings.Count != input.Bones.Length || part.RotationMappings.Count != input.Bones.Length)
                    throw new InvalidDataException("ION legacy animation mappings must match the bone count");

                foreach (var mapping in part.TranslationMappings)
                    writer.Write(mapping.FileWriteValue);
                foreach (var mapping in part.RotationMappings)
                    writer.Write(mapping.FileWriteValue);

                if (part.StaticFrame == null)
                {
                    writer.Write(0u);
                    writer.Write(0u);
                }
                else
                {
                    writer.Write((uint)part.StaticFrame.Transforms.Count);
                    writer.Write((uint)part.StaticFrame.Quaternion.Count);
                    WriteFrame(writer, part.StaticFrame);
                }

                if (part.DynamicFrames.Count != 0)
                {
                    var dynamicTranslationCount = part.DynamicFrames.First().Transforms.Count;
                    var dynamicRotationCount = part.DynamicFrames.First().Quaternion.Count;

                    if (input.Header.IonHasExplicitDynamicCounts)
                    {
                        writer.Write(dynamicTranslationCount);
                        writer.Write(dynamicRotationCount);
                        writer.Write(part.DynamicFrames.Count);
                    }

                    foreach (var frame in part.DynamicFrames)
                        WriteFrame(writer, frame);
                }
                else
                {
                    writer.Write(0);
                    writer.Write(0);
                    writer.Write(part.DeclaredFrameCount ?? 3);
                }

                writer.Write(input.Header.IonTrailingData);
                return memoryStream.ToArray();
            }

            writer.Write((uint)input.Bones.Length);
            foreach (var bone in input.Bones)
            {
                writer.Write((short)bone.Name.Length);

                for (var i = 0; i < bone.Name.Length; i++)
                    writer.Write(bone.Name[i]);
                writer.Write(bone.ParentId);
            }

            if (input.Header.Version == 8)
            {
                AnimationFileV8Writer.Write(writer, input);
                return memoryStream.ToArray();
            }

            foreach (var animationPart in input.AnimationParts)
            {
                // Body - remapping
                for (var i = 0; i < animationPart.TranslationMappings.Count; i++)
                    writer.Write(animationPart.TranslationMappings[i].FileWriteValue);

                for (var i = 0; i < animationPart.TranslationMappings.Count; i++)
                    writer.Write(animationPart.RotationMappings[i].FileWriteValue);

                // Static frame
                if (input.Header.Version == 7)
                {
                    if (animationPart.StaticFrame != null)
                    {
                        writer.Write((uint)animationPart.StaticFrame.Transforms.Count());   //staticPosCount
                        writer.Write((uint)animationPart.StaticFrame.Quaternion.Count());   //staticRotCount
                        WriteFrame(writer, animationPart.StaticFrame);
                    }
                    else
                    {
                        writer.Write((uint)0);   //staticPosCount
                        writer.Write((uint)0);   //staticRotCount
                    }
                }

                // Dyamic frame
                if (animationPart.DynamicFrames.Any())
                {
                    writer.Write(animationPart.DynamicFrames.First().Transforms.Count());   // animPosCount
                    writer.Write(animationPart.DynamicFrames.First().Quaternion.Count());   // animRotCount
                    writer.Write(animationPart.DynamicFrames.Count());                      // Frame count
                    for (var i = 0; i < animationPart.DynamicFrames.Count(); i++)
                        WriteFrame(writer, animationPart.DynamicFrames[i]);
                }
                else
                {
                    writer.Write(0);   // animPosCount
                    writer.Write(0);   // animRotCount
                    writer.Write(animationPart.DeclaredFrameCount ?? 3);
                }
            }

            return memoryStream.ToArray();
        }

        public static byte[] ConvertToBytes(AnimationFile input)
        {
            var bytes = ConvertToBytesInvernal(input);
            var tempResult = Create(new ByteChunk(bytes));  // Throws excetion and stop the save if the animation is corrupt for some reason

            return bytes;
        }


        static void WriteFrame(BinaryWriter writer, Frame frame)
        {
            for (var i = 0; i < frame.Transforms.Count(); i++)
            {
                writer.Write(frame.Transforms[i].X);
                writer.Write(frame.Transforms[i].Y);
                writer.Write(frame.Transforms[i].Z);
            }

            for (var i = 0; i < frame.Quaternion.Count(); i++)
            {
                writer.Write(QuaternionComponentToShort(frame.Quaternion[i].X));
                writer.Write(QuaternionComponentToShort(frame.Quaternion[i].Y));
                writer.Write(QuaternionComponentToShort(frame.Quaternion[i].Z));
                writer.Write(QuaternionComponentToShort(frame.Quaternion[i].W));
            }
        }

        // Rounded, and clamped after scaling: a stored -32768 reads back as -1.00003 and must write back as -32768
        internal static short QuaternionComponentToShort(float value) => (short)Math.Clamp(Math.Round(value * 32767.0f, MidpointRounding.ToEven), short.MinValue, short.MaxValue);

        static Frame ReadFrame(ByteChunk chunk, uint positions, uint rotations)
        {
            var frame = new Frame();
            for (var j = 0; j < positions; j++)
            {
                var vector = new RmvVector3(chunk.ReadSingle(), chunk.ReadSingle(), chunk.ReadSingle());
                frame.Transforms.Add(vector);
            }

            for (var j = 0; j < rotations; j++)
            {
                var maxValue = 1.0f / short.MaxValue;
                var quat = new short[4] { chunk.ReadShort(), chunk.ReadShort(), chunk.ReadShort(), chunk.ReadShort() };

                var quaternion = new RmvVector4(quat[0] * maxValue, quat[1] * maxValue, quat[2] * maxValue, quat[3] * maxValue);
                frame.Quaternion.Add(quaternion);
            }
            return frame;
        }

        public void ConvertToVersion(uint newAnimFormat, AnimationFile skeleton)
        {
            Header.Version = newAnimFormat;
            RemoveOptimizations(skeleton);
        }

        void RemoveOptimizations(AnimationFile skeleton)
        {
            foreach (var aninmationPart in AnimationParts)
            {
                var newDynamicFrames = new List<Frame>();

                var boneCount = aninmationPart.RotationMappings.Count;
                // A pose (a static frame only) is held for its declared length
                var frameCount = aninmationPart.DynamicFrames.Count;
                if (frameCount == 0 && aninmationPart.StaticFrame != null)
                    frameCount = Math.Max(1, aninmationPart.DeclaredFrameCount ?? 1);

                for (var frameIndex = 0; frameIndex < frameCount; frameIndex++)
                {
                    var newKeyframe = new Frame();

                    for (var boneIndex = 0; boneIndex < boneCount; boneIndex++)
                    {
                        var translationLookup = aninmationPart.TranslationMappings[boneIndex];

                        if (translationLookup.IsDynamic)
                            newKeyframe.Transforms.Add(aninmationPart.DynamicFrames[frameIndex].Transforms[translationLookup.Id]);
                        else if (translationLookup.IsStatic)
                            newKeyframe.Transforms.Add(aninmationPart.StaticFrame.Transforms[translationLookup.Id]);
                        else
                            newKeyframe.Transforms.Add(skeleton.AnimationParts[0].DynamicFrames[0].Transforms[boneIndex]);

                        var rotationLookup = aninmationPart.RotationMappings[boneIndex];
                        if (rotationLookup.IsDynamic)
                            newKeyframe.Quaternion.Add(aninmationPart.DynamicFrames[frameIndex].Quaternion[rotationLookup.Id]);
                        else if (rotationLookup.IsStatic)
                            newKeyframe.Quaternion.Add(aninmationPart.StaticFrame.Quaternion[rotationLookup.Id]);
                        else
                            newKeyframe.Quaternion.Add(skeleton.AnimationParts[0].DynamicFrames[0].Quaternion[boneIndex]);
                    }

                    newDynamicFrames.Add(newKeyframe);
                }

                // Update data
                var newRotMapping = new List<AnimationBoneMapping>();
                var newTransMappings = new List<AnimationBoneMapping>();

                for (var i = 0; i < boneCount; i++)
                {
                    newRotMapping.Add(new AnimationBoneMapping(i));
                    newTransMappings.Add(new AnimationBoneMapping(i));
                }

                aninmationPart.TranslationMappings = newTransMappings;
                aninmationPart.RotationMappings = newRotMapping;
                aninmationPart.DynamicFrames = newDynamicFrames;
                aninmationPart.StaticFrame = null;
            }
        }

        static bool TryLoadIonLegacyLayout(AnimationHeader header, ByteChunk chunk, out BoneInfo[] bones, out List<AnimationPart> parts)
        {
            bones = [];
            parts = [];

            if (header.Version != 8 || chunk.Index < 29 || chunk.BytesLeft < 32)
                return false;

            var headerEnd = chunk.Index;
            for (var boneCountOffset = headerEnd; boneCountOffset + 4 + 24 <= chunk.Buffer.Length; boneCountOffset += 1)
            {
                var boneCount = BitConverter.ToUInt32(chunk.Buffer, boneCountOffset);
                if (boneCount is 0 or > 4096)
                    continue;

                var recordOffset = boneCountOffset + 4;
                var valid = true;
                for (var boneIndex = 0; boneIndex < boneCount; boneIndex++)
                {
                    if (recordOffset + 6 > chunk.Buffer.Length)
                    {
                        valid = false;
                        break;
                    }

                    var nameLength = BitConverter.ToUInt16(chunk.Buffer, recordOffset);
                    if (nameLength is 0 or > 128)
                    {
                        valid = false;
                        break;
                    }

                    recordOffset += 2;
                    if (recordOffset + nameLength + 4 > chunk.Buffer.Length)
                    {
                        valid = false;
                        break;
                    }

                    var nameBytes = chunk.Buffer.AsSpan(recordOffset, nameLength);
                    if (!nameBytes.ContainsAnyExcept((byte)0))
                    {
                        valid = false;
                        break;
                    }

                    recordOffset += nameLength;
                    var parentId = BitConverter.ToInt32(chunk.Buffer, recordOffset);
                    if (parentId < -1 || parentId >= boneCount)
                    {
                        valid = false;
                        break;
                    }
                    recordOffset += 4;
                }

                if (!valid)
                    continue;

                var mappingOffset = recordOffset;
                if (mappingOffset + checked((int)boneCount * 8) > chunk.Buffer.Length)
                    continue;

                header.IsIonLegacyLayout = true;
                header.IonExtendedHeaderData = chunk.Buffer.AsSpan(headerEnd, boneCountOffset - headerEnd).ToArray();

                chunk.Index = boneCountOffset;
                var loadedBoneCount = chunk.ReadUInt32();
                bones = new BoneInfo[loadedBoneCount];
                for (var i = 0; i < loadedBoneCount; i++)
                {
                    var boneNameSize = chunk.ReadShort();
                    bones[i] = new BoneInfo
                    {
                        Name = chunk.ReadFixedLength(boneNameSize),
                        ParentId = chunk.ReadInt32(),
                        Id = i
                    };
                }

                var part = new AnimationPart();
                for (var i = 0; i < loadedBoneCount; i++)
                    part.TranslationMappings.Add(new AnimationBoneMapping(chunk.ReadInt32()));
                for (var i = 0; i < loadedBoneCount; i++)
                    part.RotationMappings.Add(new AnimationBoneMapping(chunk.ReadInt32()));

                var mappingEnd = chunk.Index;
                var staticTranslationCount = chunk.ReadUInt32();
                var staticRotationCount = chunk.ReadUInt32();

                if (staticTranslationCount != 0 || staticRotationCount != 0)
                    part.StaticFrame = ReadFrame(chunk, staticTranslationCount, staticRotationCount);

                var dynamicStart = chunk.Index;
                var dynamicTranslationCount = 0;
                var dynamicRotationCount = 0;
                var frameCount = 0;
                var expectedDynamicTranslationCount = part.TranslationMappings.Count(x => x.IsDynamic);
                var expectedDynamicRotationCount = part.RotationMappings.Count(x => x.IsDynamic);
                var explicitCounts = dynamicStart + 12 <= chunk.Buffer.Length
                    && TryReadIonDynamicCounts(chunk.Buffer, dynamicStart, expectedDynamicTranslationCount, expectedDynamicRotationCount,
                        out dynamicTranslationCount, out dynamicRotationCount, out frameCount);

                if (explicitCounts)
                {
                    header.IonHasExplicitDynamicCounts = true;
                    chunk.Advance(12);
                }

                if (dynamicTranslationCount == 0 && dynamicRotationCount == 0)
                    part.DeclaredFrameCount = frameCount;
                else
                {
                    for (var i = 0; i < frameCount; i++)
                        part.DynamicFrames.Add(ReadFrame(chunk, (uint)dynamicTranslationCount, (uint)dynamicRotationCount));
                }

                header.IonTrailingData = chunk.GetBytesFromBuffer(chunk.Index, chunk.BytesLeft);
                if (chunk.BytesLeft != 0)
                    chunk.Advance(chunk.BytesLeft);

                parts = [part];
                return true;
            }

            return false;
        }

        static bool TryReadIonDynamicCounts(byte[] buffer, int offset, int expectedTranslationCount, int expectedRotationCount, out int translationCount, out int rotationCount, out int frameCount)
        {
            translationCount = BitConverter.ToInt32(buffer, offset);
            rotationCount = BitConverter.ToInt32(buffer, offset + 4);
            frameCount = BitConverter.ToInt32(buffer, offset + 8);

            return translationCount == expectedTranslationCount
                && rotationCount == expectedRotationCount
                && frameCount >= 0
                && frameCount <= 100000;
        }
    }
}
