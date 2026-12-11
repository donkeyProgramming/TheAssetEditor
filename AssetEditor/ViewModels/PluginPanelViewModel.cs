using System;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Shared.Core.ToolCreation;

namespace AssetEditor.ViewModels
{
    /// <summary>One plugin side panel below the pack tree, and its View menu checkbox.</summary>
    public partial class PluginPanelViewModel : ObservableObject
    {
        private readonly ILogger _logger = Logging.Create<PluginPanelViewModel>();
        private readonly IServiceProvider _serviceProvider;
        // Null while the constructor sets the panel's first visibility
        private readonly Action<PluginPanelViewModel>? _visibilityChanged;
        private FrameworkElement? _view;

        public PanelRegistration Registration { get; }
        public string Id => Registration.Id;
        public string Title { get; }

        [ObservableProperty] public partial bool IsVisible { get; set; }

        public PluginPanelViewModel(PanelRegistration registration, string title, bool isVisible, IServiceProvider serviceProvider, Action<PluginPanelViewModel> visibilityChanged)
        {
            Registration = registration;
            Title = title;
            IsVisible = isVisible;
            _serviceProvider = serviceProvider;
            _visibilityChanged = visibilityChanged;
        }

        partial void OnIsVisibleChanged(bool value) => _visibilityChanged?.Invoke(this);

        /// <summary>The plugin's view, created the first time the panel is shown, with its view model as the DataContext.
        /// If either can't be created, a line saying so instead, so a broken panel doesn't take the window with it.</summary>
        public FrameworkElement View => _view ??= CreateView();

        FrameworkElement CreateView()
        {
            try
            {
                var view = (FrameworkElement)Activator.CreateInstance(Registration.ViewType)!;
                view.DataContext = _serviceProvider.GetService(Registration.ViewModelType)
                    ?? throw new InvalidOperationException($"{Registration.ViewModelType.Name} isn't registered");
                return view;
            }
            catch (Exception e)
            {
                _logger.Here().Error(e, $"The panel '{Registration.Id}' couldn't be created");
                return new TextBlock { Text = $"{Title}: {e.Message}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5) };
            }
        }
    }
}
