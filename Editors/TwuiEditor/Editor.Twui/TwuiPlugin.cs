using System.Diagnostics;
using Editors.Twui.Editor;
using Editors.Twui.Editor.ComponentEditor;
using Editors.Twui.Editor.Presentation;
using Editors.Twui.Editor.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.Twui.TwuiPlugin))]

namespace Editors.Twui
{
    public class TwuiPlugin : AssetEditorPlugin
    {
        public static readonly EditorId TwuiEditor = new("Twui_Editor");

        public override PluginInfo Info => new("twui", "Twui Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<TwuiEditor>();
            serviceCollection.AddScoped<TwuiMainView>();

            serviceCollection.AddScoped<ComponentManger>();
            serviceCollection.AddScoped<TwuiRenderComponent>();
            serviceCollection.AddScoped<TwuiPreviewBuilder>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            if (Debugger.IsAttached)
            {
                registrar
                    .AddEditor<TwuiEditor, TwuiMainView>(TwuiEditor, "Twui Editor")
                    .AddExtension(".twui.xml", EditorPriority.High);
            }
        }
    }
}
