using Editors.TextureImportExport.Importing.Presentation.PngToDds;
using Editors.Shared.Core.ImportExport;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.GameFormats.RigidModel.Types;

namespace Test.TextureImportExport.Importing.Importers.PngToDds;

public class PngToDdsImporterViewModelTests
{
    [TestCase("emp_karl_franz_01_base_colour", TextureType.BaseColour)]
    [TestCase("emp_karl_franz_01_material_map", TextureType.MaterialMap)]
    [TestCase("EMP_KARL_FRANZ_01_NORMAL", TextureType.Normal)]
    [TestCase("emp_karl_franz_01_mask", TextureType.Mask)]
    [TestCase("my_texture", TextureType.BaseColour)]
    public void GuessesTheTextureTypeFromTheGamesFileNames(string fileName, TextureType expected) =>
        Assert.That(PngToDdsImporterViewModel.GuessTextureType(fileName), Is.EqualTo(expected));

    [TestCase("a.png", ImportSupportEnum.HighPriority)]
    [TestCase("a.JPG", ImportSupportEnum.HighPriority)]
    [TestCase("a.dds", ImportSupportEnum.NotSupported)]
    [TestCase("a.glb", ImportSupportEnum.NotSupported)]
    public void OffersItselfForImages(string fileName, ImportSupportEnum expected)
    {
        var viewModel = new PngToDdsImporterViewModel(null!);
        Assert.That(viewModel.CanImportFile(new PackFile(fileName, new MemorySource([]))), Is.EqualTo(expected));
    }
}
