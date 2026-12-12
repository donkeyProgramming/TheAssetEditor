using CommunityToolkit.Mvvm.Input;
using Shared.Core.Events;

namespace Editors.HelloEditor.Panel
{
    /// <summary>The Hello side panel below the pack tree. There's one panel for the whole app, whichever editor tab is
    /// open: the host resolves its view model in the main window's scope, as it does the menu bar's.</summary>
    public partial class HelloPanelViewModel(HelloSettings settings, IUiCommandFactory commandFactory)
    {
        public string Greeting => settings.Greeting;

        [RelayCommand] private void SayHello() => commandFactory.Create<HelloGreetingCommand>().Execute();
    }
}
