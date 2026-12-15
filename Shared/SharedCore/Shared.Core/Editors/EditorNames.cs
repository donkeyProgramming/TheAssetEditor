using Shared.Core.Services;

namespace Shared.Core.Editors
{
    /// <summary>The name an editor goes by in the Editors menu and in the "which editor?" dialog.</summary>
    public static class EditorNames
    {
        /// <summary>The language key that names an editor: MenuBar.Editors.&lt;id&gt;.</summary>
        public static string LanguageKey(EditorId id) => $"MenuBar.Editors.{id}";

        /// <summary>The editor's name in the current language, or the English name it registered with if the
        /// language has no key for it.</summary>
        public static string GetEditorName(this LocalizationManager localization, EditorInfo editor)
        {
            var key = LanguageKey(editor.Id);
            var name = localization.Get(key);
            return name == key ? editor.DisplayName : name;
        }
    }
}
