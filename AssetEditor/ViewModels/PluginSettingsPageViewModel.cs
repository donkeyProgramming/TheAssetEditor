using System;
using System.Windows;
using System.Windows.Controls;
using Shared.Core.Plugins;
using Shared.Core.Settings;

namespace AssetEditor.ViewModels
{
    /// <summary>One plugin's page in Settings > Plugin settings: a copy of its settings, shown by the plugin's own view,
    /// that replaces the live settings' values on Save.</summary>
    public class PluginSettingsPageViewModel
    {
        private readonly ILogger _logger = Logging.Create<PluginSettingsPageViewModel>();
        private readonly PluginSettingsPageRegistration _registration;
        private object? _view;

        public string PluginId => _registration.PluginId;
        public string Name { get; }
        public object Settings { get; }

        public PluginSettingsPageViewModel(PluginSettingsPageRegistration registration, string name, ApplicationSettingsService settingsService)
        {
            _registration = registration;
            Name = name;
            Settings = settingsService.CreatePluginSettingsCopy(registration.PluginId, registration.SettingsType);
        }

        /// <summary>The plugin's view, made the first time the page is shown. A view that can't be made shows why
        /// instead, so one broken page doesn't stop the window from opening.</summary>
        public object View => _view ??= CreateView();

        object CreateView()
        {
            try
            {
                var view = Activator.CreateInstance(_registration.ViewType)!;
                if (view is FrameworkElement element)
                    element.DataContext = Settings;
                return view;
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Failed to create the settings page {_registration.ViewType.FullName} of plugin '{PluginId}': {e}");
                return new TextBlock { Text = $"{_registration.ViewType.Name}: {(e.InnerException ?? e).Message}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5) };
            }
        }

        public bool Apply(ApplicationSettingsService settingsService) => settingsService.ApplyPluginSettings(PluginId, Settings);
    }
}
