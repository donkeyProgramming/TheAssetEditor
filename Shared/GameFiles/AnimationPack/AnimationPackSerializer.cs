using Shared.ByteParsing;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes;

namespace Shared.GameFormats.AnimationPack
{
    public class AnimationEntryMetaData
    {
        public string Name { get; set; }
        public int StartOffset { get; set; }
        public int Size { get; set; }

        public AnimationEntryMetaData()
        { }

        public AnimationEntryMetaData(ByteChunk data)
        {
            Name = data.ReadString();
            Size = data.ReadInt32();
            StartOffset = data.Index;
        }

        public byte[] ToByteArray()
        {
            using var memStream = new MemoryStream();
            memStream.Write(ByteParsers.String.WriteCaString(Name));
            memStream.Write(ByteParsers.Int32.EncodeValue(Size, out _));
            return memStream.ToArray();
        }
    }



    public static class AnimationPackSerializer
    {
        static IAnimFileSerializer DeterminePossibleSerializers(string fullPath)
        {
            if (fullPath.Contains("animations/database/battle/bin/", StringComparison.InvariantCultureIgnoreCase))
            {
                if (fullPath.Contains("matched_combat", StringComparison.InvariantCultureIgnoreCase))
                    return new MatchedAnimFileSerializer();
                else if (fullPath.Contains(".bin", StringComparison.InvariantCultureIgnoreCase))
                    return new AnimationSetSerializer_Wh3();
                else
                    return new UnknownAnimFileSerializer();
            }
            else if (fullPath.Contains("animations/database/", StringComparison.InvariantCultureIgnoreCase))
            {
                if (fullPath.Contains("matched", StringComparison.InvariantCultureIgnoreCase))
                    return new UnknownAnimFileSerializer();
                else if (fullPath.Contains("trigger_database", StringComparison.InvariantCultureIgnoreCase))
                    return new UnknownAnimFileSerializer();
            }

            else
            {
                if (fullPath.Contains(".frg", StringComparison.InvariantCultureIgnoreCase))
                    return new AnimationSetFileSerializer();
                else if (fullPath.Contains("matched_combat", StringComparison.InvariantCultureIgnoreCase))
                    return new MatchedAnimFileSerializer();
                else if (fullPath.Contains(".bin", StringComparison.InvariantCultureIgnoreCase))
                    return new AnimationDbFileSerializer();
            }

            return new UnknownAnimFileSerializer();
        }

        /// <summary>Loads an AnimPack from the packs, naming its .frg slots by the game of the pack it's in. Warhammer
        /// II's slot list differs from Troy's from 501 up.</summary>
        public static AnimationPackFileDatabase Load(PackFile animPack, IPackFileService pfs) =>
            Load(animPack.DataSource.ReadDataAsChunk(), pfs.GetFullPath(animPack), GameOf(animPack, pfs));

        /// <summary>The game of the pack <paramref name="file"/> is in, or Unknown if it isn't in one.</summary>
        public static Game GameOf(PackFile file, IPackFileService pfs) => pfs.GetPackFileContainer(file)?.PackFileSettings.Game ?? Game.Unknown;

        public static AnimationPackFileDatabase Load(ByteChunk dataChunk, string fullPath, Game preferedGame = Game.Unknown)
        {
            var output = new AnimationPackFileDatabase(fullPath);

            var files = FindAllSubFiles(dataChunk);

            foreach (var file in files)
            {
                var fileLoader = DeterminePossibleSerializers(file.Name);
                var loadedFile = LoadFile(fileLoader, file, dataChunk, preferedGame);
                output.AddFile(loadedFile);
            }

            return output;
        }

        public static byte[] ConvertToBytes(AnimationPackFileDatabase animPack)
        {
            using var memStream = new MemoryStream();

            var totalFileCount = animPack.Files.Count();
            memStream.Write(ByteParsers.Int32.EncodeValue(totalFileCount, out _));

            foreach (var item in animPack.Files)
            {
                var itemByteArray = item.ToByteArray();
                var file = new AnimationEntryMetaData()
                {
                    Name = item.FileName,
                    Size = itemByteArray.Length
                };
                memStream.Write(file.ToByteArray());
                memStream.Write(itemByteArray);
            }

            return memStream.ToArray();
        }

        static IAnimationPackFile LoadFile(IAnimFileSerializer serializer, AnimationEntryMetaData animationInfoDataFile, ByteChunk data, Game preferedGame)
        {
            try
            {
                return serializer.Load(animationInfoDataFile, data, preferedGame);
            }
            catch
            {
                // Keep just this child's bytes; the whole pack buffer would be written back as the child on save
                var childBytes = data.GetBytesFromBuffer(animationInfoDataFile.StartOffset, animationInfoDataFile.Size);
                return new UnknownAnimFile(animationInfoDataFile.Name, childBytes);
            }
        }

        static List<AnimationEntryMetaData> FindAllSubFiles(ByteChunk data)
        {
            var toalFileCount = data.ReadInt32();
            var fileList = new List<AnimationEntryMetaData>(toalFileCount);
            for (var i = 0; i < toalFileCount; i++)
            {
                var file = new AnimationEntryMetaData(data);
                fileList.Add(file);
                data.Index += file.Size;
            }
            return fileList;
        }
    }

    public interface IAnimFileSerializer
    {
        public IAnimationPackFile Load(AnimationEntryMetaData animFileInfo, ByteChunk data, Game preferedGame);
    }

    public class UnknownAnimFileSerializer : IAnimFileSerializer
    {
        public IAnimationPackFile Load(AnimationEntryMetaData info, ByteChunk data, Game preferedGam) => new UnknownAnimFile(info.Name, data.GetBytesFromBuffer(info.StartOffset, info.Size));
    }

    public class AnimationSetFileSerializer : IAnimFileSerializer
    {
        public IAnimationPackFile Load(AnimationEntryMetaData info, ByteChunk data, Game preferedGame) => new AnimationFragmentFile(info.Name, data.GetBytesFromBuffer(info.StartOffset, info.Size), preferedGame);
    }

    public class AnimationDbFileSerializer : IAnimFileSerializer
    {
        public IAnimationPackFile Load(AnimationEntryMetaData info, ByteChunk data, Game preferedGame) => new AnimationBin(info.Name, data.GetBytesFromBuffer(info.StartOffset, info.Size));
    }

    public class MatchedAnimFileSerializer : IAnimFileSerializer
    {
        public IAnimationPackFile Load(AnimationEntryMetaData info, ByteChunk data, Game preferedGame) => new MatchedAnimFile(info.Name, data.GetBytesFromBuffer(info.StartOffset, info.Size));
    }

    public class AnimationSetSerializer_Wh3 : IAnimFileSerializer
    {
        public IAnimationPackFile Load(AnimationEntryMetaData info, ByteChunk data, Game preferedGame) => new AnimPackFileTypes.Wh3.AnimationBinWh3(info.Name, data.GetBytesFromBuffer(info.StartOffset, info.Size));
    }
}
