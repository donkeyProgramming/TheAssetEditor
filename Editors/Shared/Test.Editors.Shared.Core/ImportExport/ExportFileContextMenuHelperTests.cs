using Editors.Shared.Core.ImportExport;
using Editors.Shared.Core.ImportExport.Exporting;
using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Test.Editors.Shared.Core.ImportExport
{
    // The Export window lives in core and the formats come from plugins, so with every exporter plugin turned off
    // (Kitbash's Quick Export, for one, still shows) the user gets a plain message instead of an empty window
    public class ExportFileContextMenuHelperTests
    {
        [Test]
        public void With_no_exporter_for_the_file_it_says_so_and_opens_no_window()
        {
            var dialogs = new Mock<IStandardDialogs>();
            var commandFactory = new Mock<IUiCommandFactory>(MockBehavior.Strict);
            var exporter = new Mock<IExporterViewModel>();
            exporter.Setup(x => x.CanExportFile(It.IsAny<PackFile>())).Returns(ExportSupportEnum.NotSupported);
            var helper = new ExportFileContextMenuHelper(commandFactory.Object, [exporter.Object], dialogs.Object);
            var file = PackFile.CreateFromBytes("posed.rigid_model_v2", []);

            Assert.That(helper.CanExportFile(file), Is.False);
            helper.ShowDialog(file);

            dialogs.Verify(x => x.ShowDialogBox(It.Is<string>(m => m.Contains(".rigid_model_v2") && m.Contains("Settings > Plugins")), "Export"), Times.Once);
        }

        [Test]
        public void With_no_exporters_at_all_nothing_can_be_exported()
        {
            var helper = new ExportFileContextMenuHelper(Mock.Of<IUiCommandFactory>(), [], Mock.Of<IStandardDialogs>());

            Assert.That(helper.CanExportFile(PackFile.CreateFromBytes("a.dds", [])), Is.False);
        }

        [Test]
        public void An_exporter_that_takes_the_file_makes_it_exportable()
        {
            var exporter = new Mock<IExporterViewModel>();
            exporter.Setup(x => x.CanExportFile(It.IsAny<PackFile>())).Returns(ExportSupportEnum.Supported);
            var helper = new ExportFileContextMenuHelper(Mock.Of<IUiCommandFactory>(), [exporter.Object], Mock.Of<IStandardDialogs>());

            Assert.That(helper.CanExportFile(PackFile.CreateFromBytes("a.rigid_model_v2", [])), Is.True);
        }
    }
}
