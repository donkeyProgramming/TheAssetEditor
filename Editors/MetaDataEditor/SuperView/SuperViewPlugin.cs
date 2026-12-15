using Editors.Shared.Core.Common.BaseControl;
using Editors.SuperView.Editing;
using Editors.SuperView.Visualisation;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Editors;
using Shared.Core.Plugins;

[assembly: AssetEditorPlugin(typeof(Editors.SuperView.SuperViewPlugin))]

namespace Editors.SuperView
{
    public class SuperViewPlugin : AssetEditorPlugin
    {
        public static readonly EditorId SuperViewEditor = new("SuperView_Editor");

        public override PluginInfo Info => new("superview", "SuperView");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<SuperViewViewModel>();
            serviceCollection.AddScoped<CombatMetaDataEditSession>();
            serviceCollection.AddScoped<CombatMetaDataGizmoComponent>();
            serviceCollection.AddScoped<MetaDataMarkerPickerComponent>();

            serviceCollection.AddScoped<IMetaDataBuilder, MetaDataBuilder>(); // Needs heavy refactorying!

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<SuperViewViewModel, EditorHostView>(SuperViewEditor, "SuperView")
                .AddToEditorsMenu(EditorsMenuSection.Top);
        }
    }
}
