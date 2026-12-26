using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

namespace AssetEditor.ViewModels
{
    public class RecentPackFileItem
    {
        public RecentPackFileItem(string header, Action execute)
        {
            Header = header;
            Command = new RelayCommand(execute);
        }

        public string Header { get; set; }

        public ICommand Command { get; }
    }
}
