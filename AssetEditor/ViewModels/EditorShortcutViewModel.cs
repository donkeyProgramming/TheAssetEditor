using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.Events;

namespace AssetEditor.ViewModels
{
    public partial class EditorShortcutViewModel
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly EditorId _editor;

        public string DisplayName { get; set; }
        public string? ToolTip { get; init; }
        public bool IsSectionHeader => false;

        public EditorShortcutViewModel(EditorInfo editorInfo, IUiCommandFactory commandFactory)
        {
            _uiCommandFactory = commandFactory;
            _editor = editorInfo.Id;
            DisplayName = editorInfo.DisplayName;
        }

        [RelayCommand] private void OpenEditor() => _uiCommandFactory.Create<OpenEditorCommand>().Execute(_editor);
    }

    /// <summary>A non-clickable rule and small title between groups of editors in the Editors menu.</summary>
    public class EditorsMenuSectionHeaderViewModel(string title)
    {
        public string Title { get; } = title;
        public bool IsSectionHeader => true;
    }

    /// <summary>An item a plugin or the focused editor added to the menu bar, or a separator between a plugin's groups.</summary>
    public class PluginMenuItemViewModel(string header, ICommand? command, KeyGesture? shortcut = null)
    {
        public static PluginMenuItemViewModel Separator { get; } = new(string.Empty, null);

        public string Header { get; } = header;
        public string? ToolTip { get; init; }
        public ICommand? Command { get; } = command;
        /// <summary>The key that runs it, if it got the one it asked for. The main window binds it.</summary>
        public KeyGesture? Shortcut { get; } = shortcut;
        /// <summary>The shortcut as the menu shows it, or null.</summary>
        public string? ShortcutText => Shortcut == null ? null : MainMenuShortcuts.Text(Shortcut);
        public bool IsSeparator => Command == null;
    }
}
