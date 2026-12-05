namespace Editors.HelloEditor
{
    /// <summary>The plugin's section of ApplicationSettings.json, stored under Plugins.hello. Inject it to read or
    /// change it, and save with ApplicationSettingsService.Save. New fields get their default here when an older
    /// settings file doesn't have them.</summary>
    public class HelloSettings
    {
        public string Greeting { get; set; } = "Hello from a plugin";
        public float CubeSize { get; set; } = 1;
    }
}
