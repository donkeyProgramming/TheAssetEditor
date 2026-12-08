using System.Collections.ObjectModel;
using System.Diagnostics;
using Shared.Core.ErrorHandling;

namespace Shared.Ui.BaseDialogs.ErrorListDialog
{

    public partial class ErrorListViewModel
    {
        public ObservableCollection<ErrorListDataItem> ErrorItems { get; set; } = new ObservableCollection<ErrorListDataItem>();
        public string WindowTitle { get; set; } = "Error";

    }
}
