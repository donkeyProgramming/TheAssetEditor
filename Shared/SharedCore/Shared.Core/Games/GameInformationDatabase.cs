using Shared.Core.PackFiles.Models;

namespace Shared.Core.Games
{
    public enum GameTypeEnum
    {
        Unknown = -1,
        Arena = 0,
        Attila,
        Empire,
        Napoleon,
        RomeRemastered,
        Rome2,
        Shogun2,
        ThreeKingdoms,
        ThronesOfBritannia,
        Warhammer,
        Warhammer2,
        Warhammer3,
        Troy,
        Pharaoh,
        PharaohDynasties
    }

    public enum GameBnkVersion : uint
    {
        Unsupported = 0,
        Warhammer3 = 2147483784,
        Attila = 112
    }

    public enum WwiseProjectId : uint
    {
        Unsupported = 0,
        Warhammer3 = 2361,
        PharaohDynasties = 13601,
    }

    public enum PackFileVersion
    {
        PFH0,
        PFH2,
        PFH3,
        PFH4,
        PFH5,
        PFH6,
        PFH7,
        PFH8
    }

    public enum WsModelVersion
    {
        Unknown = 0,
        Version1,
        Version2,
        Version3,
    }

    public enum EncryptionKeystream
    {
        Unknown = 0,
        None,
        ThirtyTwoBitComplement,
        SixtyFourBitComplement,
    }

    public class GameInformation
    {
        public required GameTypeEnum Type { get; init; }
        public required string DisplayName { get; init; }
        public required PackFileVersion PackFileVersion { get; init; }
        public PackFileVersion? ModPackFileVersion { get; init; }
        public CompressionFormat DefaultCompressionFormat { get; init; } = CompressionFormat.None;
        // How CA compresses certain file types, file types not listed use the default format
        public Dictionary<CompressionFormat, List<string>> FileTypeCompressionFormats { get; init; } = [];
        // Only compress tables in WH3 (and newer games?) as compressed tables are bugged in older games
        public CompressionFormat TablesCompressionFormat { get; init; } = CompressionFormat.None;
        public EncryptionKeystream EncryptionKeystream { get; init; } = EncryptionKeystream.None;
        public WsModelVersion? WsModelVersion { get; init; }
        public GameBnkVersion BankGeneratorVersion { get; init; } = GameBnkVersion.Unsupported;
        public WwiseProjectId WwiseProjectId { get; init; } = WwiseProjectId.Unsupported;

        public PackFileVersion GetPackFileVersion(PackFileCAType type)
        {
            if (type == PackFileCAType.MOD && ModPackFileVersion.HasValue)
                return ModPackFileVersion.Value;
            else
                return PackFileVersion;
        }

        public List<CompressionFormat> GetCompressionFormats() => FileTypeCompressionFormats.Keys
            .Append(DefaultCompressionFormat)
            .Append(TablesCompressionFormat)
            .Where(compressionFormat => compressionFormat != CompressionFormat.None)
            .Distinct()
            .ToList();

        public bool SupportsCompression() => GetCompressionFormats().Count != 0;
    }

    public static class GameInformationDatabase
    {
        public static Dictionary<GameTypeEnum, GameInformation> Games { get; private set; }

        static GameInformationDatabase()
        {
            var rome2 = new GameInformation
            {
                Type = GameTypeEnum.Rome2,
                DisplayName = "Rome II",
                PackFileVersion = PackFileVersion.PFH4,
                EncryptionKeystream = EncryptionKeystream.ThirtyTwoBitComplement,
            };

            var attila = new GameInformation
            {
                Type = GameTypeEnum.Attila,
                DisplayName = "Attila",
                PackFileVersion = PackFileVersion.PFH4,
                EncryptionKeystream = EncryptionKeystream.ThirtyTwoBitComplement,
                BankGeneratorVersion = GameBnkVersion.Attila,
            };

            var warhammer = new GameInformation
            {
                Type = GameTypeEnum.Warhammer,
                DisplayName = "Warhammer",
                PackFileVersion = PackFileVersion.PFH4,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WsModelVersion = WsModelVersion.Unknown,
            };

            var warhammer2 = new GameInformation
            {
                Type = GameTypeEnum.Warhammer2,
                DisplayName = "Warhammer II",
                PackFileVersion = PackFileVersion.PFH5,
                FileTypeCompressionFormats = new() { [CompressionFormat.Lzma1] = [".bin"] },
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WsModelVersion = WsModelVersion.Version1,
            };

            var thronesOfBritannia = new GameInformation
            {
                Type = GameTypeEnum.ThronesOfBritannia,
                DisplayName = "Thrones of Britannia",
                PackFileVersion = PackFileVersion.PFH4,
                EncryptionKeystream = EncryptionKeystream.ThirtyTwoBitComplement,
            };

            var threeKingdoms = new GameInformation
            {
                Type = GameTypeEnum.ThreeKingdoms,
                DisplayName = "Three Kingdoms",
                PackFileVersion = PackFileVersion.PFH5,
                WsModelVersion = WsModelVersion.Version1,
            };

            var troy = new GameInformation
            {
                Type = GameTypeEnum.Troy,
                DisplayName = "Troy",
                PackFileVersion = PackFileVersion.PFH5,
                // Mod packs are PFH6 in Troy per RPFM
                ModPackFileVersion = PackFileVersion.PFH6,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WsModelVersion = WsModelVersion.Unknown,
            };

            var warhammer3 = new GameInformation
            {
                Type = GameTypeEnum.Warhammer3,
                DisplayName = "Warhammer III",
                PackFileVersion = PackFileVersion.PFH5,
                DefaultCompressionFormat = CompressionFormat.Zstd,
                FileTypeCompressionFormats = new()
                {
                    [CompressionFormat.None] =
                    [
                        // In CA packs these files are exclusively in this format
                        ".bnk",
                        ".ca_vp8",
                        ".fxc",
                        ".hlsl_compiled",
                        ".log",
                        ".manifest",
                        // WEMs sound tinny if compressed
                        ".wem",
                        // In CA packs these files are mostly in this format
                        ".rigid_model_v2",
                        ".xml",
                        // Action Events don't play if the DAT file their names are stored in is compressed
                        ".dat",
                        // Files without an extension. CA predominantly compress these but we don't
                        "",
                        // How RPFM formats these files
                        ".rpfm_reserved",
                        // .wav files aren't in CA packs but probably better not to compress them
                        ".wav",
                    ],
                    [CompressionFormat.Lz4] =
                    [
                        // In CA packs these files are exclusively in this format
                        ".animpack",
                        ".collision",
                        ".cs2",
                        ".exr",
                        ".mvscene",
                        ".variantmeshdefinition",
                        ".wsmodel",
                        ".xt",
                        // In CA packs these files are mostly in this format
                        ".material",
                        ".parsed",
                    ],
                },
                TablesCompressionFormat = CompressionFormat.Zstd,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WsModelVersion = WsModelVersion.Version3,
                BankGeneratorVersion = GameBnkVersion.Warhammer3,
                WwiseProjectId = WwiseProjectId.Warhammer3,
            };

            var pharaoh = new GameInformation
            {
                Type = GameTypeEnum.Pharaoh,
                DisplayName = "Pharaoh",
                PackFileVersion = PackFileVersion.PFH5,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WsModelVersion = WsModelVersion.Unknown,
            };

            var pharaohDynasties = new GameInformation
            {
                Type = GameTypeEnum.PharaohDynasties,
                DisplayName = "Pharaoh Dynasties",
                PackFileVersion = PackFileVersion.PFH5,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WsModelVersion = WsModelVersion.Unknown,
                WwiseProjectId = WwiseProjectId.PharaohDynasties,
            };

            Games = new Dictionary<GameTypeEnum, GameInformation>
            {
                { GameTypeEnum.Rome2, rome2 },
                { GameTypeEnum.Attila, attila },
                { GameTypeEnum.Warhammer, warhammer },
                { GameTypeEnum.Warhammer2, warhammer2 },
                { GameTypeEnum.ThronesOfBritannia, thronesOfBritannia },
                { GameTypeEnum.ThreeKingdoms, threeKingdoms },
                { GameTypeEnum.Troy, troy },
                { GameTypeEnum.Warhammer3, warhammer3 },
                { GameTypeEnum.Pharaoh, pharaoh },
                { GameTypeEnum.PharaohDynasties, pharaohDynasties }
            };
        }

        public static GameInformation GetGameById(GameTypeEnum game)
        {
            if (game != GameTypeEnum.Unknown && Games.TryGetValue(game, out var information))
                return information;

            throw new InvalidOperationException($"A supported game must be selected before processing files. The selected game is {game}.");
        }


        public static void ValidateGame(GameInformation intendedGame, GameTypeEnum recordedGame)
        {
            GetGameById(intendedGame.Type);
            if (recordedGame == GameTypeEnum.Unknown || !Games.TryGetValue(recordedGame, out var recordedGameInformation))
                throw new InvalidOperationException($"The pack or project has no supported game recorded ({recordedGame}).");
            if (recordedGame != intendedGame.Type)
                throw new InvalidOperationException($"This pack or project is configured for {recordedGameInformation.DisplayName}, but the active game is {intendedGame.DisplayName}. Select the matching game and restart the application.");
        }

        public static string GetEnumAsString(GameTypeEnum game)
        {
            return game switch
            {
                GameTypeEnum.Unknown => "Unknown",
                GameTypeEnum.Arena => "Arena",
                GameTypeEnum.Attila => "Attila",
                GameTypeEnum.Empire => "Empire",
                GameTypeEnum.Napoleon => "Napoleon",
                GameTypeEnum.RomeRemastered => "Rome Remastered",
                GameTypeEnum.Rome2 => "Rome II",
                GameTypeEnum.Shogun2 => "Shogun 2",
                GameTypeEnum.ThreeKingdoms => "Three Kingdoms",
                GameTypeEnum.ThronesOfBritannia => "Thrones of Britannia",
                GameTypeEnum.Warhammer => "Warhammer",
                GameTypeEnum.Warhammer2 => "Warhammer II",
                GameTypeEnum.Warhammer3 => "Warhammer III",
                GameTypeEnum.Troy => "Troy",
                GameTypeEnum.Pharaoh => "Pharaoh",
                GameTypeEnum.PharaohDynasties => "Pharaoh Dynasties",
                _ => throw new Exception($"Unknown game - {game}"),
            };
        }
    }
}
