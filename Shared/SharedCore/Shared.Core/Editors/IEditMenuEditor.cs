using System.Windows.Input;

namespace Shared.Core.Editors
{
    /// <summary>An editor with Edit menu items that no other editor has. AE shows them after Delete, only while the editor has
    /// focus.</summary>
    public interface IEditMenuEditor : IEditor
    {
        /// <summary>Read each time the menu opens.</summary>
        IReadOnlyList<EditMenuItem> EditMenuItems { get; }
    }

    /// <summary>The item is greyed out while the command can't execute. A language key with .ToolTip after this one gives it a
    /// tooltip.</summary>
    public record EditMenuItem(string LanguageKey, ICommand Command);
}
