using AssetEditor.Services;
using Shared.Core.Settings;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    /// <summary>Boots everything AssetEditor.exe does: core, every built-in plugin, and the exe's own services.</summary>
    /// <param name="pluginSearchPaths">Loads the plugins in these folders too, as the app does with
    /// %USERPROFILE%\AssetEditor\Plugins.</param>
    public sealed class AppTestRunner(IReadOnlyList<string>? pluginSearchPaths = null, bool forceValidateServiceScopes = true)
        : AssetEditorTestRunner(AssetEditorHost.CreateSetup(), pluginSearchPaths, GameTypeEnum.Warhammer3, forceValidateServiceScopes);
}
