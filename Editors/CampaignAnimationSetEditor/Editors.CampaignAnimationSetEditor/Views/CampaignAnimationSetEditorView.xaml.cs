using System.Windows.Controls;
using Editors.CampaignAnimationSetEditor.ViewModels;
using Shared.Ui.Common;

namespace Editors.CampaignAnimationSetEditor.Views
{
    public partial class CampaignAnimationSetEditorView : UserControl
    {
        public CampaignAnimationSetEditorView()
        {
            InitializeComponent();
            EditWatcher.Attach(this, () => (DataContext as CampaignAnimationSetEditorViewModel)?.MaybeEdited());
        }
    }
}
