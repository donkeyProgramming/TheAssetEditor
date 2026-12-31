using Editors.DawnOfWar4Reference;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Plugins;
using Shared.Ui.BaseDialogs.PackFileTree;

[assembly: AssetEditorPlugin(typeof(Editors.DawnOfWar4Reference.DawnOfWar4ReferencePlugin))]

namespace Editors.DawnOfWar4Reference;

public sealed class DawnOfWar4ReferencePlugin : AssetEditorPlugin
{
    public override PluginInfo Info => new("dawn-of-war-4-reference", "Dawn of War IV Reference");

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<D4ReferenceMountService>();
        services.AddTransient<AddD4ReferenceCommand>();
        services.AddTransient<RefreshD4ReferenceCommand>();
        services.AddTransient<RemoveD4ReferenceCommand>();
        services.AddTransient<OpenD4MeshCommand>();
        services.AddTransient<IFileOpenInterceptor>(provider => provider.GetRequiredService<OpenD4MeshCommand>());
        services.AddTransient<IPackFileTooltipProvider, D4ReferenceTooltipProvider>();
    }

    public override void Register(IPluginRegistrar registrar)
    {
        registrar.AddSettings<D4ReferenceSettings, D4ReferenceSettingsView>();
        registrar.AddStartupTask<D4ReferenceStartupTask>();
        registrar.AddMenuItem<AddD4ReferenceCommand>(global::Shared.Core.Editors.MainMenu.File, "DawnOfWar4Reference.Add");
        registrar.AddMenuItem<RefreshD4ReferenceCommand>(global::Shared.Core.Editors.MainMenu.File, "DawnOfWar4Reference.Refresh");
        registrar.AddMenuItem<RemoveD4ReferenceCommand>(global::Shared.Core.Editors.MainMenu.File, "DawnOfWar4Reference.Remove");
        registrar.AddFileIcon(".d4mesh", "pack://application:,,,/Editors.DawnOfWar4Reference;component/Icons/mesh.png");
        registrar.AddFileIcon(".d4texture", "pack://application:,,,/Editors.DawnOfWar4Reference;component/Icons/texture.png");
        registrar.AddFileIcon(".d4hierarchy", "pack://application:,,,/Editors.DawnOfWar4Reference;component/Icons/mesh.png");
    }
}
