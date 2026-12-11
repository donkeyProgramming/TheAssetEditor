using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Editors.TextureEditor;
using Editors.TextureEditor.ViewModels;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Test.TestingUtility.Shared;

namespace Test.E2EVerification
{
    [Apartment(ApartmentState.STA)]
    public class TextureEditorTests
    {
        static byte[] Png(int size)
        {
            var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, new byte[size * size * 4], size * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }

        // Two packs with a texture at the same path, as when a mod replaces one of the game's
        [Test]
        public void ShowsTheFileItWasGiven_NotTheOneItsPathFindsFirst()
        {
            using var runner = new AssetEditorTestRunner([new TextureEditorPlugin()]);
            runner.CreateCaContainer();
            var first = runner.CreateEmptyPackFile("first", false);
            var second = runner.CreateEmptyPackFile("second", false);
            var texture = PackFile.CreateFromBytes("flag.png", Png(16));
            var otherTexture = PackFile.CreateFromBytes("flag.png", Png(32));
            runner.PackFileService.AddFilesToPack(first, [new NewPackFileEntry("ui", texture)]);
            runner.PackFileService.AddFilesToPack(second, [new NewPackFileEntry("ui", otherTexture)]);
            Assert.That(runner.PackFileService.FindFile(@"ui\flag.png"), Is.SameAs(otherTexture), "precondition");

            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute<TextureEditorViewModel>(texture, TextureEditorPlugin.TextureEditor);

            Assert.That(editor.ViewModel.Width.Value, Is.EqualTo(16));
        }
    }
}
