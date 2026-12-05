using Shared.Core.Events;
using Shared.Core.Services;

namespace Editors.HelloEditor
{
    /// <summary>Hello > Say Hello. The menu item creates the command through DI each time it's clicked.</summary>
    public class HelloGreetingCommand(IStandardDialogs dialogs, HelloSettings settings, LocalizationManager localization) : IAeCommand
    {
        public void Execute() => dialogs.ShowDialogBox(settings.Greeting, localization.Get("Hello.Greeting.Title"));
    }
}
