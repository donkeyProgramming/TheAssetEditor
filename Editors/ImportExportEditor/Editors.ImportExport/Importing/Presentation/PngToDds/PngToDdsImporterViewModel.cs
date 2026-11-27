using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Editors.ImportExport.Importing.Importers.GltfToRmv.Helper;
using Editors.ImportExport.Importing.Importers.PngToDds;
using Editors.ImportExport.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel.Types;
using Shared.Ui.Common.DataTemplates;

namespace Editors.ImportExport.Importing.Presentation.PngToDds
{
    // Turns an image edited outside the game, such as a texture exported with Dds_to_Png, back into a .dds.
    public partial class PngToDdsImporterViewModel : ObservableObject, IImporterViewModel, IViewProvider<PngToDdsImporterView>
    {
        private readonly IPackFileService _packFileService;

        public string DisplayName => "Png_to_Dds";
        public string OutputExtension => ".dds";
        public string[] InputExtensions => [".png", ".jpg", ".jpeg"];

        // The game's own file name suffixes, the same in every language, so they aren't localised.
        public IReadOnlyList<KeyValuePair<string, TextureType>> TextureTypes { get; } =
        [
            new("base_colour", TextureType.BaseColour),
            new("material_map", TextureType.MaterialMap),
            new("normal", TextureType.Normal),
            new("mask", TextureType.Mask),
        ];

        [ObservableProperty, NotifyPropertyChangedFor(nameof(CanConvertFromBlender))] TextureType _textureType = TextureType.BaseColour;
        [ObservableProperty] bool _convertFromBlender = true;
        [ObservableProperty] bool _overwriteExisting = false;

        // Only material and normal maps have a Blender layout to convert from.
        public bool CanConvertFromBlender => TextureType is TextureType.MaterialMap or TextureType.Normal;

        public PngToDdsImporterViewModel(IPackFileService packFileService)
        {
            _packFileService = packFileService;
        }

        public ImportSupportEnum CanImportFile(PackFile file)
        {
            var extension = Path.GetExtension(file.Name);
            return InputExtensions.Any(x => x.Equals(extension, StringComparison.OrdinalIgnoreCase)) ? ImportSupportEnum.HighPriority : ImportSupportEnum.NotSupported;
        }

        public void Initialize(PackFile inputFile) => TextureType = GuessTextureType(Path.GetFileNameWithoutExtension(inputFile.Name));

        public static TextureType GuessTextureType(string fileName)
        {
            var name = fileName.ToLowerInvariant();
            if (name.Contains("material_map"))
                return TextureType.MaterialMap;
            if (name.Contains("normal"))
                return TextureType.Normal;
            if (name.Contains("mask"))
                return TextureType.Mask;
            return TextureType.BaseColour;
        }

        public ImportResult Execute(PackFile importSource, string outputPath, IPackFileContainer packFileContainer, GameTypeEnum gameType, IProgress<ImportProgress>? progress, CancellationToken cancellationToken)
        {
            try
            {
                var ddsName = Path.GetFileNameWithoutExtension(importSource.Name) + ".dds";
                var ddsPath = string.IsNullOrEmpty(outputPath) ? ddsName : Path.Combine(outputPath, ddsName);

                var ddsFile = PngToDdsImporter.Import(importSource.Name, TextureType, gameType, ddsName, CanConvertFromBlender && ConvertFromBlender);
                var conflicts = PackFileDispatcherWriter.AddFilesToPackIfNoConflicts(_packFileService, packFileContainer, [new NewPackFileEntry(outputPath, ddsFile)], [ddsPath], OverwriteExisting);
                if (conflicts.Count != 0)
                    return ImportResult.Failure([$"{ddsPath} already exists. Tick Overwrite existing file to replace it."]);

                return ImportResult.Success([ddsPath]);
            }
            catch (Exception e)
            {
                return ImportResult.Failure(e);
            }
        }
    }
}
