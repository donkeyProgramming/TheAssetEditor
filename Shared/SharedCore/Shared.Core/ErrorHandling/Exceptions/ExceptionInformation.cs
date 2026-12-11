using Shared.Core.Games;
using Shared.Core.Settings;

namespace Shared.Core.ErrorHandling.Exceptions
{
    public record ExceptionPackFileContainerInfo(bool IsMainEditable, bool IsCa, string Name, string? SystemPath);
    public record ExceptionInstance(string Message, string[] StackTrace);
    /// <summary>A plugin, for the report: its id, name, version, whether it comes with AssetEditor, the folder it was loaded from, and the AssetEditor version it was built for, if it says.</summary>
    public record ExceptionPluginInfo(string Id, string Name, string Version, bool IsBuiltIn, string? Folder, string? BuiltForVersion)
    {
        public override string ToString() => $"{Name} ({Id}) {Version}, " + (IsBuiltIn ? "built-in" : Folder) + (BuiltForVersion == null ? "" : $", built for {BuiltForVersion}");
    }
    public record GraphicsResourceScopeInfo(string ScopeOwner, bool IsCurrentScope, int ResourceCount, List<string> Resources);

    public class ExceptionInformation
    {
        // Info about loaded packfile
        public List<ExceptionPackFileContainerInfo> ActivePackFiles { get; set; } = [];

        // General info
        public GameTypeEnum CurrentGame { get; set; }

        public ApplicationSettings? Settings { get; set; }
        public uint NumberOfOpenEditors { get; set; }
        public uint NumberOfOpenedEditors { get; set; }
        public double RunTimeInSeconds { get; set; }
        public string AssetEditorVersion { get; set; } = "Not set";

        // Exception Info
        public ExceptionInstance[] ExceptionInfo { get; set; } = [];
        /// <summary>The exception itself, for the providers. Not part of the copied report, which has <see cref="ExceptionInfo"/>.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public Exception? Exception { get; set; }

        // Plugin info
        /// <summary>The plugins whose code is in the stack traces, innermost exception's first.</summary>
        public List<ExceptionPluginInfo> PluginsInStackTrace { get; set; } = [];
        /// <summary>The plugin of the current editor.</summary>
        public ExceptionPluginInfo? CurrentEditorPlugin { get; set; }
        /// <summary>The loaded plugins that don't come with AssetEditor.</summary>
        public List<ExceptionPluginInfo> FolderPlugins { get; set; } = [];

        // Contex info
        public string? CurrentEditorName { get; set; }
        public string EditorInputFile { get; set; } = "Not set";
        public string EditorInputFileFull { get; set; } = "Not set";
        public string EditorInputFilePack { get; set; } = "Not set";
        public string CurrentEditorGraphicsResourceScopeOwner { get; set; } = "Not set";
        public int CurrentEditorGraphicsResourceCount { get; set; }
        public List<string> CurrentEditorGraphicsResources { get; set; } = [];
        public string CurrentEditorGraphicsResourceInfoError { get; set; } = "";
        public List<GraphicsResourceScopeInfo> GraphicsResourceScopes { get; set; } = [];
        public List<string> LogHistory { get; set; } = [];
        public string UserMessage { get; set; } = "";

        // System info
        public string Culture { get; internal set; } = "Not set";
        public string OSVersion { get; internal set; } = "Not set";
    }
}
