using Shared.Core.Services;

namespace Shared.Core.Editors
{
    /// <summary>The name an editor goes by in the Editors menu and in the "which editor?" dialog.</summary>
    public static class EditorNames
    {
        /// <summary>The language key that names an editor: MenuBar.Editors.&lt;id&gt;.</summary>
        public static string LanguageKey(EditorId id) => $"MenuBar.Editors.{id}";

        /// <summary>The language key that names the kind of file an editor makes: MenuBar.File.NewFile.&lt;id&gt;.</summary>
        public static string NewFileLanguageKey(EditorId id) => $"MenuBar.File.NewFile.{id}";

        /// <summary>The editor's name in the current language, or the English name it registered with if the
        /// language has no key for it.</summary>
        public static string GetEditorName(this LocalizationManager localization, EditorInfo editor)
        {
            var key = LanguageKey(editor.Id);
            var name = localization.Get(key);
            return name == key ? editor.DisplayName : name;
        }

        /// <summary>What File > New File calls the kind of file the editor makes, or the editor's name if the language has
        /// no key for it.</summary>
        public static string GetNewFileName(this LocalizationManager localization, EditorInfo editor)
        {
            var key = NewFileLanguageKey(editor.Id);
            var name = localization.Get(key);
            return name == key ? localization.GetEditorName(editor) : name;
        }
    }
}
