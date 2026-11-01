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
        PFH6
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
        public List<CompressionFormat> CompressionFormats { get; init; } = [CompressionFormat.None];
        public EncryptionKeystream EncryptionKeystream { get; init; } = EncryptionKeystream.None;
        public WsModelVersion? WsModelVersion { get; init; }
        public GameBnkVersion BankGeneratorVersion { get; init; } = GameBnkVersion.Unsupported;
        public WwiseProjectId WwiseProjectId { get; init; } = WwiseProjectId.Unsupported;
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
                CompressionFormats = [CompressionFormat.Lzma1],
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
                CompressionFormats = [CompressionFormat.Lzma1],
                WsModelVersion = WsModelVersion.Version1,
            };

            var troy = new GameInformation
            {
                Type = GameTypeEnum.Troy,
                DisplayName = "Troy",
                PackFileVersion = PackFileVersion.PFH5,
                CompressionFormats = [CompressionFormat.Lzma1],
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WsModelVersion = WsModelVersion.Unknown,
            };

            var warhammer3 = new GameInformation
            {
                Type = GameTypeEnum.Warhammer3,
                DisplayName = "Warhammer III",
                PackFileVersion = PackFileVersion.PFH5,
                CompressionFormats = [CompressionFormat.Lzma1, CompressionFormat.Lz4, CompressionFormat.Zstd],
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
                CompressionFormats = [CompressionFormat.Lzma1],
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WsModelVersion = WsModelVersion.Unknown,
            };

            var pharaohDynasties = new GameInformation
            {
                Type = GameTypeEnum.PharaohDynasties,
                DisplayName = "Pharaoh Dynasties",
                PackFileVersion = PackFileVersion.PFH5,
                CompressionFormats = [CompressionFormat.Lzma1],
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
            return Games[game];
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
