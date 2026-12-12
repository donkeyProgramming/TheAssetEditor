using System.Runtime.InteropServices;

namespace AssetEditor.Services
{
    /// <summary>Starting AssetEditor with Shift held, or with --no-plugins, loads none of the plugins the user installed or
    /// pointed ASSETEDITOR_PLUGIN_PATHS at, so a plugin that stops AssetEditor from starting can be turned off or removed
    /// in Settings > Plugins. The built-in plugins still load.</summary>
    public static class SafeStart
    {
        public const string Argument = "--no-plugins";

        /// <summary>English, as the other reasons a plugin didn't load are, since the language isn't loaded yet.</summary>
        public const string NotLoadedReason = "Not loaded: AssetEditor was started with Shift held or with --no-plugins. Start it normally to load it.";

        public static bool IsRequested(IEnumerable<string> arguments) =>
            arguments.Contains(Argument, StringComparer.OrdinalIgnoreCase) || IsShiftDown();

        // There's no window yet, so WPF's keyboard doesn't know; this asks Windows directly
        static bool IsShiftDown() => (GetAsyncKeyState(VkShift) & 0x8000) != 0;

        const int VkShift = 0x10;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);
    }
}
