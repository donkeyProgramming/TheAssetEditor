using System.Xml;
using Editors.Twui;
using Editors.Twui.Editor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.PackFiles.Models;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace E2EVerification
{
    public class TwuiEditorTests
    {
        // The open file is how File > Open File finds its tab again, and how the tab closes or reloads with it
        [Test]
        public void A_loaded_file_is_the_open_one_and_names_the_tab()
        {
            const string name = "dlc25_bog_main.twui.xml";
            using var runner = new AssetEditorTestRunner([new TwuiPlugin()]);
            runner.CreateCaContainer();
            using var scope = runner.ServiceProvider.CreateScope();
            var editor = scope.ServiceProvider.GetRequiredService<TwuiEditor>();
            var file = PackFile.CreateFromBytes(name, File.ReadAllBytes(Path.Combine(PathHelper.GetDataFolder("Data\\twui_pack"), "ui", "campaign ui", name)));

            editor.LoadFile(file);
            Assert.That(editor.CurrentFile, Is.SameAs(file));
            Assert.That(editor.DisplayName, Is.EqualTo(name));
            Assert.That(editor.ParsedTwuiFile!.Componenets, Is.Not.Empty);

            Assert.Throws<XmlException>(() => editor.LoadFile(PackFile.CreateFromASCII("broken.twui.xml", "not xml")));
            Assert.That(editor.CurrentFile, Is.SameAs(file));
            Assert.That(editor.DisplayName, Is.EqualTo(name));
        }
    }
}
