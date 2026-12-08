using AssetEditor.ViewModels;
using AssetEditor.Views.About;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Events;

namespace AssetEditor.UiCommands
{
    public class OpenAboutWindowCommand(IServiceProvider serviceProvider) : IAeCommand
    {
        public void Execute()
        {
            var window = serviceProvider.GetRequiredService<AboutWindow>();
            window.DataContext = serviceProvider.GetRequiredService<AboutViewModel>();
            window.ShowDialog();
        }
    }
}
