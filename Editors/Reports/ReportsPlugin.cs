using Editors.Reports.Animation;
using Editors.Reports.Audio;
using Editors.Reports.Bmd;
using Editors.Reports.DeepSearch;
using Editors.Reports.Files;
using Editors.Reports.Geometry;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

[assembly: AssetEditorPlugin(typeof(Editors.Reports.ReportsPlugin))]

namespace Editors.Reports
{
    public class ReportsPlugin : AssetEditorPlugin
    {
        public override PluginInfo Info => new("reports", "Reports");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<DeepSearchReport>();
            serviceCollection.AddTransient<DeepSearchCommand>();

            serviceCollection.AddTransient<MaterialReportCommand>();
            serviceCollection.AddTransient<MaterialReportGenerator>();

            serviceCollection.AddTransient<FileListReportCommand>();
            serviceCollection.AddTransient<FileListReportGenerator>();

            serviceCollection.AddTransient<GenerateMetaJsonDataReportCommand>();
            serviceCollection.AddTransient<AnimMetaDataJsonGenerator>();

            serviceCollection.AddTransient<GenerateMetaDataReportCommand>();
            serviceCollection.AddTransient<AnimMetaDataReportGenerator>();

            serviceCollection.AddTransient<Rmv2ReportCommand>();
            serviceCollection.AddTransient<Rmv2ReportGenerator>();

            serviceCollection.AddTransient<BmdReportCommand>();
            serviceCollection.AddTransient<BmdReportGenerator>();

            serviceCollection.AddTransient<RmvToTextCommand>();
            serviceCollection.AddTransient<RmvToTextReport>();
            serviceCollection.AddSingleton<IPackFileContextMenuRegistration, ReportsPackFileContextMenuRegistration>();

            serviceCollection.AddTransient<GenerateDialogueEventInfoPrinterReportCommand>();
            serviceCollection.AddTransient<DialogueEventInfoPrinter>();

            serviceCollection.AddTransient<GenerateDialogueEventAndEventNamePrinterReportCommand>();
            serviceCollection.AddTransient<DialogueEventAndEventNamePrinter>();

            serviceCollection.AddTransient<GenerateDatDumperReportCommand>();
            serviceCollection.AddTransient<DatDumper>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar.AddMenuItem<Rmv2ReportCommand>(MainMenu.Reports, "MenuBar.Reports.Rmv2");
            registrar.AddMenuItem<BmdReportCommand>(MainMenu.Reports, "MenuBar.Reports.Bmd");
            registrar.AddMenuItem<GenerateMetaDataReportCommand>(MainMenu.Reports, "MenuBar.Reports.MetaData");
            registrar.AddMenuItem<FileListReportCommand>(MainMenu.Reports, "MenuBar.Reports.FileList");
            registrar.AddMenuItem<GenerateMetaJsonDataReportCommand>(MainMenu.Reports, "MenuBar.Reports.MetaJsons");
            registrar.AddMenuItem<MaterialReportCommand>(MainMenu.Reports, "MenuBar.Reports.Materials");
            registrar.AddMenuItem<GenerateDialogueEventInfoPrinterReportCommand>(MainMenu.Reports, "MenuBar.Reports.DialogueEventsStateGroups");
            registrar.AddMenuItem<GenerateDialogueEventAndEventNamePrinterReportCommand>(MainMenu.Reports, "MenuBar.Reports.DialogueEventNames");
            registrar.AddMenuItem<GenerateDatDumperReportCommand>(MainMenu.Reports, "MenuBar.Reports.DatDump");

            registrar.AddMenuItem<DeepSearchCommand>(MainMenu.Reports, "MenuBar.Reports.Search", group: "Search");
        }
    }

    public class ReportsPackFileContextMenuRegistration : IPackFileContextMenuRegistration
    {
        public void Register(PackFileContextMenuRegistry registry)
        {
            registry.RegisterPackFileContextMenuItem<RmvToTextCommand>(ContextMenuType.MainApplication, path: "Reports", priority: 50, ContextMenuCluster.Reports);
        }
    }
}
