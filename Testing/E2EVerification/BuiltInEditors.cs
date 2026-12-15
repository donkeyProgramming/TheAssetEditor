using AssetEditor.Services;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Plugins;

namespace E2EVerification
{
    // The editors the built-in plugins register, read without booting AssetEditor, so a TestCaseSource can list them
    // during test discovery cheaply. BuiltInEditorsTests checks it against what a booted runner registers.
    static class BuiltInEditors
    {
        public static List<EditorId> EditorsMenu() => All().Where(x => x.ShowInEditorsMenu).Select(x => x.Id).ToList();

        public static List<EditorInfo> All()
        {
            var editors = new List<EditorInfo>();
            foreach (var plugin in BuiltInPlugins.Load())
            {
                var registrar = new PluginRegistrar(new ServiceCollection(), plugin.Info.Id);
                plugin.Register(registrar);
                editors.AddRange(registrar.Editors);
            }

            return editors;
        }
    }
}
