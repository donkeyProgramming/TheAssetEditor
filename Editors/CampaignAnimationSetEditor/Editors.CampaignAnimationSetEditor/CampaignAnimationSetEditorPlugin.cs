using Editors.CampaignAnimationSetEditor.Services;
using Editors.CampaignAnimationSetEditor.ViewModels;
using Editors.CampaignAnimationSetEditor.Views;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.CampaignAnimationSetEditor.CampaignAnimationSetEditorPlugin))]

namespace Editors.CampaignAnimationSetEditor
{
    public class CampaignAnimationSetEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId CampaignAnimationSetEditor = new("XML_CampaginBin_Edtior");

        public override PluginInfo Info => new("campaign-animation-set-editor", "Campaign Animation Set Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            // Views
            serviceCollection.AddTransient<CampaignAnimationSetEditorView>();

            // ViewModels
            serviceCollection.AddScoped<CampaignAnimationSetEditorViewModel>();
            serviceCollection.AddScoped<IEditorInterface, CampaignAnimationSetEditorViewModel>();

            // Services
            serviceCollection.AddTransient<FreezeRootBoneCommand>();
            serviceCollection.AddTransient<CampaignAnimationSetGeneratorService>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<CampaignAnimationSetEditorViewModel, CampaignAnimationSetEditorView>(CampaignAnimationSetEditor, "Campaign Animation Set Editor")
                .AddExtension(".bin", EditorPriority.High)
                .ValidForFoldersContaining(@"animations\campaign\database")
                .AddToToolsMenu(ToolsMenuSection.Animation);
        }
    }
}
