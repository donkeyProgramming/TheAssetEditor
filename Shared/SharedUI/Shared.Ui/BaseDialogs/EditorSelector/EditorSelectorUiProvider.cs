using System.Windows;
using Shared.Core.Editors;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.EditorSelector
{
    public class EditorSelectorUiProvider : IEditorSelectorUiProvider
    {
        private readonly LocalizationManager _localization;

        public EditorSelectorUiProvider(LocalizationManager localization)
        {
            _localization = localization;
        }

        public EditorInfo? CreateAndShow(IReadOnlyList<EditorInfo> editors)
        {
            var window = new EditorSelectorWindow() { Owner = Application.Current.MainWindow };

            foreach (var item in GetChoices(editors, _localization))
                window.PossibleEditors.Items.Add(item);
            window.PossibleEditors.SelectedItem = window.PossibleEditors.Items[0];

            var result = window.ShowDialog();
            if (result == true && window.PossibleEditors.SelectedItem is EditorChoice selected)
                return selected.Editor;

            return null;
        }

        /// <summary>The dialog's list: each editor by its name in the current language, in the order given, then a
        /// choice that opens none.</summary>
        public static List<EditorChoice> GetChoices(IEnumerable<EditorInfo> editors, LocalizationManager localization)
        {
            var choices = editors.Select(x => new EditorChoice(x, localization.GetEditorName(x))).ToList();
            choices.Add(new EditorChoice(null, localization.Get("Dialog.EditorSelector.None")));
            return choices;
        }
    }

    /// <summary>One line in the "which editor?" dialog. A null <see cref="Editor"/> opens none.</summary>
    public record EditorChoice(EditorInfo? Editor, string Name)
    {
        public override string ToString() => Name;
    }
}
