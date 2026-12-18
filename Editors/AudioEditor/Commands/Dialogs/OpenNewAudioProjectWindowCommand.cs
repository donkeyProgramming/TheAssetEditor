using Editors.Audio.AudioEditor.Presentation.NewAudioProject;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Events;

namespace Editors.Audio.AudioEditor.Commands.Dialogs
{
    public class OpenNewAudioProjectWindowCommand(IServiceProvider serviceProvider) : IAeCommand
    {
        private readonly IServiceProvider _serviceProvider = serviceProvider;

        void IAeCommand.Execute() => Execute();

        /// <summary>True when the user created a project, false when they cancelled.</summary>
        public bool Execute()
        {
            var window = _serviceProvider.GetRequiredService<NewAudioProjectWindow>();
            var viewModel = _serviceProvider.GetRequiredService<NewAudioProjectViewModel>();
            viewModel.SetCloseAction(window.Close);
            window.DataContext = viewModel;
            window.ShowDialog();
            return viewModel.IsCreated;
        }
    }
}
