using Shared.Core.PackFiles.Models;

namespace Shared.Core.Games
{
    public enum Game
    {
        Unknown,
        Empire,
        Napoleon,
        Shogun2,
        Rome2,
        Attila,
        Warhammer,
        Warhammer2,
        ThronesOfBritannia,
        ThreeKingdoms,
        Troy,
        RomeRemastered,
        Warhammer3,
        Pharaoh,
        PharaohDynasties,
        FruitOfTheDragon
    }

    public enum BankGeneratorVersion : uint
    {
        Unsupported = 0,
        Attila = 112,
        Warhammer3 = 2147483784,
        FruitOfTheDragon = 2147483798
    }

    public enum WwiseProjectId : uint
    {
        Unsupported = 0,
        Warhammer3 = 2361,
        PharaohDynasties = 13601,
        FruitOfTheDragon = 11883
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

    public enum EncryptionKeystream
    {
        Unknown = 0,
        None,
        ThirtyTwoBitComplement,
        SixtyFourBitComplement
    }

    public class GameInformation
    {
        public required Game Game { get; init; }
        public required string DisplayName { get; init; }
        public required PackFileVersion PackFileVersion { get; init; }
        public PackFileVersion? ModPackFileVersion { get; init; }
        public CompressionFormat DefaultCompressionFormat { get; init; } = CompressionFormat.None;
        // How CA compresses certain file types, file types not listed use the default format
        public Dictionary<CompressionFormat, List<string>> FileTypeCompressionFormats { get; init; } = [];
        // Only compress tables in WH3 (and newer games?) as compressed tables are bugged in older games
        public CompressionFormat TablesCompressionFormat { get; init; } = CompressionFormat.None;
        public EncryptionKeystream EncryptionKeystream { get; init; } = EncryptionKeystream.None;
        public BankGeneratorVersion BankGeneratorVersion { get; init; } = BankGeneratorVersion.Unsupported;
        public WwiseProjectId WwiseProjectId { get; init; } = WwiseProjectId.Unsupported;
        public List<GameLanguage> Languages { get; init; } = [];
        // Work in progress: only offered in the UI while a debugger is attached, see GetSelectableGames
        public bool IsDebugOnly { get; init; }
        // The game's folder under steamapps\common, for the example path in Settings. A game without one gets a hint
        // without an example
        public string? SteamInstallFolder { get; init; }

        public PackFileVersion GetPackFileVersion(PackFileType type)
        {
            if (type == PackFileType.MOD && ModPackFileVersion.HasValue)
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
        public static Dictionary<Game, GameInformation> Games { get; private set; }

        static GameInformationDatabase()
        {
            var rome2 = new GameInformation
            {
                Game = Game.Rome2,
                DisplayName = "Rome II",
                SteamInstallFolder = "Total War Rome II",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Turkish
                ],
                PackFileVersion = PackFileVersion.PFH4,
                EncryptionKeystream = EncryptionKeystream.ThirtyTwoBitComplement
            };

            var attila = new GameInformation
            {
                Game = Game.Attila,
                DisplayName = "Attila",
                SteamInstallFolder = "Total War Attila",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Turkish
                ],
                PackFileVersion = PackFileVersion.PFH4,
                EncryptionKeystream = EncryptionKeystream.ThirtyTwoBitComplement,
                BankGeneratorVersion = BankGeneratorVersion.Attila
            };

            var warhammer = new GameInformation
            {
                Game = Game.Warhammer,
                DisplayName = "Warhammer",
                SteamInstallFolder = "Total War WARHAMMER",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Turkish,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese
                ],
                PackFileVersion = PackFileVersion.PFH4,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement
            };

            var warhammer2 = new GameInformation
            {
                Game = Game.Warhammer2,
                DisplayName = "Warhammer II",
                SteamInstallFolder = "Total War WARHAMMER II",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Turkish,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese
                ],
                PackFileVersion = PackFileVersion.PFH5,
                FileTypeCompressionFormats = new() { [CompressionFormat.Lzma1] = [".bin"] },
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement
            };

            var thronesOfBritannia = new GameInformation
            {
                Game = Game.ThronesOfBritannia,
                DisplayName = "Thrones of Britannia",
                SteamInstallFolder = "Total War Saga Thrones of Britannia",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Turkish,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese
                ],
                PackFileVersion = PackFileVersion.PFH4,
                EncryptionKeystream = EncryptionKeystream.ThirtyTwoBitComplement
            };

            var threeKingdoms = new GameInformation
            {
                Game = Game.ThreeKingdoms,
                DisplayName = "Three Kingdoms",
                SteamInstallFolder = "Total War THREE KINGDOMS",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Turkish,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese
                ],
                PackFileVersion = PackFileVersion.PFH5
            };

            var troy = new GameInformation
            {
                Game = Game.Troy,
                DisplayName = "Troy",
                SteamInstallFolder = "Total War Saga TROY",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Turkish,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese
                ],
                PackFileVersion = PackFileVersion.PFH5,
                // Mod packs are PFH6 in Troy per RPFM
                ModPackFileVersion = PackFileVersion.PFH6,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement
            };

            var warhammer3 = new GameInformation
            {
                Game = Game.Warhammer3,
                DisplayName = "Warhammer III",
                SteamInstallFolder = "Total War WARHAMMER III",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Turkish,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese
                ],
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
                        ".wav"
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
                        ".parsed"
                    ]
                },
                TablesCompressionFormat = CompressionFormat.Zstd,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                BankGeneratorVersion = BankGeneratorVersion.Warhammer3,
                WwiseProjectId = WwiseProjectId.Warhammer3
            };

            var pharaoh = new GameInformation
            {
                Game = Game.Pharaoh,
                DisplayName = "Pharaoh",
                SteamInstallFolder = "Total War PHARAOH",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Czech,
                    GameLanguage.Turkish,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese
                ],
                PackFileVersion = PackFileVersion.PFH5,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement
            };

            var pharaohDynasties = new GameInformation
            {
                Game = Game.PharaohDynasties,
                DisplayName = "Pharaoh Dynasties",
                SteamInstallFolder = "Total War PHARAOH DYNASTIES",
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Czech,
                    GameLanguage.Turkish,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese
                ],
                PackFileVersion = PackFileVersion.PFH5,
                EncryptionKeystream = EncryptionKeystream.SixtyFourBitComplement,
                WwiseProjectId = WwiseProjectId.PharaohDynasties
            };

            var fruitOfTheDragon = new GameInformation
            {
                Game = Game.FruitOfTheDragon,
                DisplayName = "Fruit of the Dragon",
                IsDebugOnly = true,
                Languages =
                [
                    GameLanguage.English,
                    GameLanguage.French,
                    GameLanguage.German,
                    GameLanguage.Italian,
                    GameLanguage.Spanish,
                    GameLanguage.Polish,
                    GameLanguage.Russian,
                    GameLanguage.Czech,
                    GameLanguage.Korean,
                    GameLanguage.BrazilianPortuguese,
                    GameLanguage.SimplifiedChinese,
                    GameLanguage.TraditionalChinese,
                    GameLanguage.LatinAmericanSpanish,
                    GameLanguage.Japanese
                ],
                PackFileVersion = PackFileVersion.PFH8,
                DefaultCompressionFormat = CompressionFormat.Lz4,
                FileTypeCompressionFormats = new()
                {
                    [CompressionFormat.None] =
                    [
                        // In CA packs these files are exclusively in this format
                        ".ca_vp8",
                        ".compressed_map",
                        ".cufglyphs",
                        ".png",
                        ".wem"
                    ]
                },
                TablesCompressionFormat = CompressionFormat.Lz4,
                EncryptionKeystream = EncryptionKeystream.None,
                BankGeneratorVersion = BankGeneratorVersion.FruitOfTheDragon,
                WwiseProjectId = WwiseProjectId.FruitOfTheDragon
            };

            Games = new Dictionary<Game, GameInformation>
            {
                { Game.Rome2, rome2 },
                { Game.Attila, attila },
                { Game.Warhammer, warhammer },
                { Game.Warhammer2, warhammer2 },
                { Game.ThronesOfBritannia, thronesOfBritannia },
                { Game.ThreeKingdoms, threeKingdoms },
                { Game.Troy, troy },
                { Game.Warhammer3, warhammer3 },
                { Game.Pharaoh, pharaoh },
                { Game.PharaohDynasties, pharaohDynasties },
                { Game.FruitOfTheDragon, fruitOfTheDragon }
            };
        }

        /// <summary>The games to offer in menus and settings. <see cref="Games"/> also holds the ones that are still being worked on.</summary>
        public static IEnumerable<GameInformation> GetSelectableGames(bool isDebugging) => Games.Values.Where(game => isDebugging || game.IsDebugOnly == false);

        public static GameInformation GetGameById(Game game)
        {
            if (game != Game.Unknown && Games.TryGetValue(game, out var information))
                return information;

            throw new InvalidOperationException($"A supported game must be selected before processing files. The game given is {game}.");
        }


        public static void ValidateGame(GameInformation intendedGame, Game recordedGame)
        {
            GetGameById(intendedGame.Game);
            if (recordedGame == Game.Unknown || !Games.TryGetValue(recordedGame, out var recordedGameInformation))
                throw new InvalidOperationException($"The pack or project has no supported game recorded ({recordedGame}).");
            if (recordedGame != intendedGame.Game)
                throw new GameMismatchException($"This pack or project is configured for {recordedGameInformation.DisplayName}, but the active game is {intendedGame.DisplayName}. Select the matching game and restart the application.");
        }

        public static string GetEnumAsString(Game game)
        {
            return game switch
            {
                Game.Unknown => "Unknown",
                Game.Empire => "Empire",
                Game.Napoleon => "Napoleon",
                Game.Shogun2 => "Shogun 2",
                Game.Rome2 => "Rome II",
                Game.Attila => "Attila",
                Game.Warhammer => "Warhammer",
                Game.Warhammer2 => "Warhammer II",
                Game.ThronesOfBritannia => "Thrones of Britannia",
                Game.ThreeKingdoms => "Three Kingdoms",
                Game.Troy => "Troy",
                Game.RomeRemastered => "Rome Remastered",
                Game.Warhammer3 => "Warhammer III",
                Game.Pharaoh => "Pharaoh",
                Game.PharaohDynasties => "Pharaoh Dynasties",
                Game.FruitOfTheDragon => "Fruit of the Dragon",
                _ => throw new Exception($"Unknown game - {game}")
            };
        }
    }
}
