using System.Diagnostics;
using System.IO;
using Editors.AnimationFragmentEditor.AnimationPack.Converters.AnimationBinWh3Converter;
using Newtonsoft.Json;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.GameFormats.Animation;
using Shared.GameFormats.AnimationMeta.Parsing;
using Shared.GameFormats.AnimationPack;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes.Wh3;

namespace Editors.AnimationFragmentEditor.Reports
{
    public class GenerateMetaJsonDataReportCommand(AnimMetaDataJsonGenerator generator) : IAeCommand
    {
        public void Execute() => generator.Create();
    }

    public class AnimMetaDataJsonGenerator
    {
        private readonly ILogger _logger = Logging.Create<AnimMetaDataJsonGenerator>();
        private readonly IPackFileService _pfs;
        private readonly ApplicationSettingsService _settingsService;

        private readonly MetaDataFileParser _metaDataFileParser;
        private readonly JsonSerializerSettings _jsonOptions;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        public AnimMetaDataJsonGenerator(IPackFileService pfs, ApplicationSettingsService settingsService, MetaDataFileParser metaDataFileParser, IStandardDialogs standardDialogs, LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _pfs = pfs;
            _settingsService = settingsService;
            _metaDataFileParser = metaDataFileParser;
            _jsonOptions = new JsonSerializerSettings { Formatting = Formatting.Indented };
        }

        void DumpAsJson(string gameOutputDir, string fileName, object data)
        {
            var jsonString = JsonConvert.SerializeObject(data, _jsonOptions);
            var jsonFilePath = Path.Join(gameOutputDir, fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(jsonFilePath));
            File.WriteAllText(jsonFilePath, jsonString);
        }

        public void Create()
        {
            var gameName = GameInformationDatabase.GetGameById(_settingsService.CurrentSettings.CurrentGame).DisplayName;
            var timeStamp = DateTime.Now.ToString("yyyyMMddHHmmssfff");
            var gameOutputDir = $"{DirectoryHelper.ReportsDirectory}\\MetaDataJsons\\{gameName}_{timeStamp}\\";
            if (Directory.Exists(gameOutputDir))
                Directory.Delete(gameOutputDir, true);
            DirectoryHelper.EnsureCreated(gameOutputDir);

            //dump animationTable
            var packFileContainer = _pfs.GetAllPackfileContainers();
            var animPack = packFileContainer[0].FindFile("animations\\database\\battle\\bin\\animation_tables.animpack");
            var animPackFile = AnimationPackSerializer.Load(animPack.DataSource.ReadDataAsChunk(), _pfs.GetFullPath(animPack));

            var converter = new AnimationBinWh3FileToXmlConverter(null, _metaDataFileParser, null);
            foreach (var animFile in animPackFile.Files)
            {
                if (animFile is not AnimationBinWh3)
                    continue;

                try
                {
                    var text = converter.GetText(animFile.ToByteArray());
                    var xmlFilePath = Path.Join(gameOutputDir, animFile.FileName + ".xml");
                    Directory.CreateDirectory(Path.GetDirectoryName(xmlFilePath));
                    File.WriteAllText(xmlFilePath, text);
                }
                catch (Exception e)
                {
                    _logger.Here().Information($"Animation set parsing failed {animFile.FileName} - {e.Message}");
                }
            }

            var allMeta = PackFileServiceUtility.FindAllWithExtentionIncludePaths(_pfs, ".meta");
            foreach (var (fileName, packFile) in allMeta)
            {
                try
                {
                    var data = packFile.DataSource.ReadData();
                    if (data.Length == 0)
                        continue;

                    var metaData = _metaDataFileParser.ParseFile(data);
                    DumpAsJson(gameOutputDir, fileName + ".json", metaData);
                }
                catch (Exception e)
                {
                    _logger.Here().Information($"Meta parsing failed {fileName} - {e.Message}");
                }
            }

            var allAnimations = PackFileServiceUtility.FindAllWithExtentionIncludePaths(_pfs, ".anim");
            foreach (var (fileName, packFile) in allAnimations)
            {
                try
                {
                    var animationHeader = AnimationFile.GetAnimationHeader(packFile);
                    DumpAsJson(gameOutputDir, fileName + ".header.json", animationHeader);
                }
                catch (Exception e)
                {
                    _logger.Here().Information($"Animation parsing failed {fileName} - {e.Message}");
                }
            }

            _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("MetaJsonsReport.Done"), gameOutputDir), _localizationManager.Get("MetaJsonsReport.DoneTitle"));
            Process.Start("explorer.exe", gameOutputDir);
        }
    }
}
