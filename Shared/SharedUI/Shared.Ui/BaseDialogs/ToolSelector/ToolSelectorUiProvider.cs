using System.Collections.Generic;
using System.Linq;
using System.Windows;
using CommonControls.BaseDialogs.ToolSelector;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace Shared.Ui.BaseDialogs.ToolSelector
{
    public class ToolSelectorUiProvider : IToolSelectorUiProvider
    {
        private readonly LocalizationManager _localization;

        public ToolSelectorUiProvider(LocalizationManager localization)
        {
            _localization = localization;
        }

        public EditorInfo? CreateAndShow(IReadOnlyList<EditorInfo> editors)
        {
            var window = new ToolSelectorWindow() { Owner = Application.Current.MainWindow };

            foreach (var item in GetChoices(editors, _localization))
                window.PossibleTools.Items.Add(item);
            window.PossibleTools.SelectedItem = window.PossibleTools.Items[0];

            var result = window.ShowDialog();
            if (result == true && window.PossibleTools.SelectedItem is ToolChoice selected)
                return selected.Editor;

            return null;
        }

        /// <summary>The dialog's list: each editor by its name in the current language, in the order given, then a
        /// choice that opens none.</summary>
        public static List<ToolChoice> GetChoices(IEnumerable<EditorInfo> editors, LocalizationManager localization)
        {
            var choices = editors.Select(x => new ToolChoice(x, localization.GetEditorName(x))).ToList();
            choices.Add(new ToolChoice(null, localization.Get("Dialog.ToolSelector.None")));
            return choices;
        }
    }

    /// <summary>One line in the "which editor?" dialog. A null <see cref="Editor"/> opens none.</summary>
    public record ToolChoice(EditorInfo? Editor, string Name)
    {
        public override string ToString() => Name;
    }
}
