using System.Collections.Generic;
using System.Windows;
using CommonControls.BaseDialogs.ToolSelector;
using Shared.Core.ToolCreation;

namespace Shared.Ui.BaseDialogs.ToolSelector
{
    public class ToolSelectorUiProvider : IToolSelectorUiProvider
    {
        const string None = "None";

        public EditorInfo? CreateAndShow(IReadOnlyList<EditorInfo> editors)
        {
            var window = new ToolSelectorWindow() { Owner = Application.Current.MainWindow };

            foreach (var editor in editors)
                window.PossibleTools.Items.Add(new ToolChoice(editor, editor.Id.ToString()));
            window.PossibleTools.Items.Add(new ToolChoice(null, None));
            window.PossibleTools.SelectedItem = window.PossibleTools.Items[0];

            var result = window.ShowDialog();
            if (result == true && window.PossibleTools.SelectedItem is ToolChoice choice)
                return choice.Editor;

            return null;
        }

        record ToolChoice(EditorInfo? Editor, string Name)
        {
            public override string ToString() => Name;
        }
    }
}
