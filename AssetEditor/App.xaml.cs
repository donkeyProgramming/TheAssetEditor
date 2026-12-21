using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Threading;
using AssetEditor.Hosting;
using AssetEditor.Hosting.Plugins;
using AssetEditor.Services;
using AssetEditor.Themes;
using AssetEditor.UiCommands;
using AssetEditor.ViewModels;
using AssetEditor.Views;
using CommunityToolkit.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using Shared.Core.DevConfig;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Ui.Common;

namespace AssetEditor
{
    public partial class App : Application, IAssetEditorMain
    {
        IServiceProvider? _serviceProvider;
        RunningInstance? _runningInstance;
        bool _isMainWindowShown;
        bool _hasStartupFailed;

        public IServiceProvider ServiceProvider 
        {
            get 
            {
                Guard.IsNotNull(_serviceProvider, nameof(ServiceProvider));
                return _serviceProvider;
            } 
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            try
            {
                Start(e);
            }
            catch
            {
                // DispatcherUnhandledExceptionHandler shows the error, and exits if there is no main window to go on with
                _hasStartupFailed = _isMainWindowShown == false;
                throw;
            }
        }

        private void Start(StartupEventArgs e)
        {
            var filePath = FileAssociations.FindFile(e.Args);
            // First, so that a copy started only to hand its file over closes before doing anything else
            if (filePath != null && RunningInstance.HandOver(filePath))
            {
                Shutdown();
                return;
            }

            _runningInstance = new RunningInstance();
            _runningInstance.Start();

            ApplicationStateRecorder.Initialize();
            PackFileLog.IsLoggingEnabled = false;

            // Windows starts AssetEditor in the folder of the file that was double-clicked, which would keep that folder in use
            Environment.CurrentDirectory = AppContext.BaseDirectory;

            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Current.DispatcherUnhandledException += new DispatcherUnhandledExceptionEventHandler(DispatcherUnhandledExceptionHandler);

            var forceValidateServiceScopes = Debugger.IsAttached;
            // Before any plugin is loaded, since a loaded plugin's files can't be replaced
            var pluginInstaller = PluginInstaller.CreateDefault();
            pluginInstaller.ApplyPending();

            // Plugins in folders, the built-in ones in the Plugins folder beside the exe included, are found, and the
            // ones turned off in Settings > Plugins skipped, before the settings service exists, so the disabled list is
            // read from the settings file directly
            var pluginSearchPaths = PluginDiscovery.DefaultSearchPaths();
            var disabledPlugins = PluginDiscovery.ReadDisabledPlugins(ApplicationSettingsService.SettingsFile);
            // Plugins the online list withdrew aren't loaded, if the user installed them. Startup can't wait for the list,
            // so this is the one saved last time; CheckForRevokedPlugins downloads it again once the window is up.
            var revocations = PluginRevocations.ReadSaved(PluginListService.DefaultCacheFile);
            string? RevokedReason(PluginCandidate candidate) =>
                candidate.Manifest is { } manifest && pluginInstaller.Manages(candidate.Folder) ? revocations.ReasonFor(manifest.Id, manifest.Version) : null;
            // So that one which stops AssetEditor from starting can be removed
            var pluginsNotLoadedReason = SafeStart.IsRequested(e.Args) ? SafeStart.NotLoadedReason : null;
            _serviceProvider = new DependencyInjectionConfig(AssetEditorHost.CreateSetup(), pluginSearchPaths: pluginSearchPaths, disabledPlugins: disabledPlugins, builtInPluginsFolder: PluginDiscovery.BuiltInPluginsFolder,
                    revokedReason: RevokedReason, pluginsNotLoadedReason: pluginsNotLoadedReason)
                .Build(forceValidateServiceScopes, services => services.AddSingleton(pluginInstaller));

            // Building the services set up the log
            foreach (var failure in pluginInstaller.Failures)
                Logging.Create<App>().Here().Error($"Couldn't install, update or remove the plugin {failure.Id}: {failure.Message}");

            var uiCommandFactory = _serviceProvider.GetRequiredService<IUiCommandFactory>();

            var settingsService = _serviceProvider.GetRequiredService<ApplicationSettingsService>();
            settingsService.AllowSettingsUpdate = true;
            settingsService.Load();
            if (settingsService.HasResetUnreadableSettings)
                MessageBox.Show("Your settings couldn't be read, so they have been reset to the defaults.", "Settings reset");

            // The log was started before the settings were read
            Logging.SetFileLevel(settingsService.CurrentSettings.DetailedLogging ? LogEventLevel.Debug : LogEventLevel.Information);
            var keepLogsForDays = settingsService.CurrentSettings.KeepLogsForDays;
            _ = Task.Run(() => Logging.DeleteOldLogs(DirectoryHelper.LogDirectory, keepLogsForDays, DateTime.Now));

            // Auto-detect system language for first-time users
            if (settingsService.CurrentSettings.IsFirstTimeStartingApplication)
            {
                var detectedLang = DetectSystemLanguage();
                if (File.Exists(Path.Combine(AppContext.BaseDirectory, $"Language_{detectedLang}.json")))
                    settingsService.CurrentSettings.SelectedLangauge = detectedLang;
                settingsService.Save();
            }

            var localizationManager = _serviceProvider.GetRequiredService<LocalizationManager>();
            localizationManager.GetPossibleLanguages();
            localizationManager.LoadLanguage(settingsService.CurrentSettings.SelectedLangauge);

            // Show the settings window if it's the first time AE is run
            if (settingsService.CurrentSettings.IsFirstTimeStartingApplication)
                HandleFirstTimeSettings(uiCommandFactory, settingsService);

            var devConfigManager = _serviceProvider.GetRequiredService<DevelopmentConfigurationManager>();
            devConfigManager.Initialize(e);
            devConfigManager.OverrideSettings();

            // Load all packfiles
            if (settingsService.CurrentSettings.LoadCaPacksByDefault)
                LoadCAPackFiles(settingsService);

            devConfigManager.CreateTestPackFiles();
            devConfigManager.OpenFileOnLoad();

            ShowMainWindow();

            // The host's startup work, then the plugins', such as the IPC server and the game-files audio cache build
            StartupTasks.RunAll(_serviceProvider);
            ShowPluginFailures();

#if !DEBUG
            // A development build would take project files and packs over from the installed one
            RegisterFileTypes();
#endif
            if (settingsService.CurrentSettings.CheckForUpdatesAtStartup)
                _ = CheckVersion(uiCommandFactory, settingsService.CurrentSettings.SkippedUpdateVersion);
            _ = CheckForRevokedPlugins();

            // Last, as a project that can't be opened throws, which would skip whatever came after
            _runningInstance.StartOpening(path => Dispatcher.BeginInvoke(() => OpenHandedOverFile(path)));
            if (filePath != null)
                OpenFile(uiCommandFactory, filePath);
        }

        private void OpenHandedOverFile(string path)
        {
            if (_serviceProvider == null || MainWindow == null)
                return;

            if (MainWindow.WindowState == WindowState.Minimized)
                SystemCommands.RestoreWindow(MainWindow);
            MainWindow.Activate();

            var filePath = FileAssociations.FindFile([path]);
            if (filePath != null)
                OpenFile(_serviceProvider.GetRequiredService<IUiCommandFactory>(), filePath);
        }

        private static void OpenFile(IUiCommandFactory uiCommandFactory, string filePath)
        {
            if (FileAssociations.IsPack(filePath))
                uiCommandFactory.Create<OpenPackCommand>().Open(filePath);
            else
                uiCommandFactory.Create<OpenProjectCommand>().Open(filePath);
        }

        private static void RegisterFileTypes()
        {
            try
            {
                FileAssociations.Register();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                Logging.Create<App>().Here().Error(exception, "Registering the file types with Windows failed");
            }
        }

        private static void HandleFirstTimeSettings(IUiCommandFactory uiCommandFactory, ApplicationSettingsService settingsService)
        {
            uiCommandFactory.Create<OpenSettingsDialogCommand>().Execute();

            settingsService.CurrentSettings.IsFirstTimeStartingApplication = false;
            settingsService.Save();
        }

        private static string DetectSystemLanguage()
        {
            var twoLetter = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return twoLetter switch
            {
                "zh" => "cn",
                "en" => "en",
                "fr" => "fr",
                _ => "en"
            };
        }

        private void LoadCAPackFiles(ApplicationSettingsService settingsService)
        {
            var gamePath = settingsService.GetGamePathForCurrentGame();
            if (gamePath != null)
            {
                var packfileService = _serviceProvider.GetRequiredService<IPackFileService>();
                var containerLoader = _serviceProvider.GetRequiredService<IPackFileContainerLoader>();
                var loadRes = containerLoader.CreateFromGame(PackFileContainerType.Database);

                if (loadRes == null)
                {
                    var localizationManager = _serviceProvider.GetRequiredService<LocalizationManager>();
                    var messageKey = Directory.Exists(gamePath) ? "Startup.GamePacksLoadFailed" : "Startup.GameFolderMissing";
                    _serviceProvider.GetRequiredService<IMessageDialogs>().ShowDialogBox(string.Format(localizationManager.Get(messageKey), gamePath), localizationManager.Get("Dialog.ErrorTitle"));
                }
                else
                    packfileService.AddContainer(loadRes);
            }
        }

        void ShowMainWindow()
        {
            var applicationSettingsService = _serviceProvider.GetRequiredService<ApplicationSettingsService>();
            ThemesController.SetTheme(applicationSettingsService.CurrentSettings.Theme);

            var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.DataContext = _serviceProvider.GetRequiredService<MainViewModel>();
            mainWindow.Closed += OnMainWindowClosed;
            mainWindow.Show();
            _isMainWindowShown = true;

            // Ensure the window doesn't cover up the windows bar
            mainWindow.MaxHeight = SystemParameters.MaximizedPrimaryScreenHeight;
            mainWindow.MaxWidth = SystemParameters.MaximizedPrimaryScreenWidth;

            if (applicationSettingsService.CurrentSettings.StartMaximised == true)
                SystemCommands.MaximizeWindow(mainWindow);
        }

        private void OnMainWindowClosed(object sender, EventArgs e)
        {
            foreach (Window window in Current.Windows)
                window.Close();
            DisposeServices();
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _runningInstance?.Dispose();
            DisposeServices();
            base.OnExit(e);
        }

        // Stops what the plugins started, such as the IPC server, by disposing the singletons that need it
        private void DisposeServices()
        {
            if (_serviceProvider is not IDisposable disposable)
                return;
            _serviceProvider = null;

            try
            {
                disposable.Dispose();
            }
            catch (Exception exception)
            {
                Logging.Create<App>().Here().Error(exception, "Disposing the services on exit failed");
            }
        }


        private static async Task CheckVersion(IUiCommandFactory uiCommandFactory, string? skippedVersion)
        {
            // Nothing awaits this, so an error that got out would go unseen
            try
            {
                var newerReleases = await VersionChecker.GetNewerReleases();
                if (newerReleases != null && !VersionChecker.IsSkipped(newerReleases[0], skippedVersion))
                    uiCommandFactory.Create<OpenUpdaterWindowCommand>(x => x.Configure(newerReleases)).Execute();
            }
            catch (Exception exception)
            {
                Logging.Create<App>().Here().Error(exception, "Checking for a newer version failed");
            }
        }

        // Said once the window is up, so it's in front of it. Settings > Plugins has the full error.
        private void ShowPluginFailures()
        {
            var lines = PluginFailureNotice.FailedPluginLines(_serviceProvider!.GetRequiredService<PluginCatalog>());
            if (lines == null)
                return;

            var localization = _serviceProvider!.GetRequiredService<LocalizationManager>();
            _serviceProvider!.GetRequiredService<IStandardDialogs>()
                .ShowDialogBox(string.Format(localization.Get("PluginLoadFailed.Message"), lines), localization.Get("PluginLoadFailed.Title"));
        }

        // A plugin withdrawn since the list was last downloaded is loaded now. It isn't loaded from the next start, and the
        // user is told why. Only asks for the list when the user has installed plugins.
        private async Task CheckForRevokedPlugins()
        {
            try
            {
                var installer = _serviceProvider!.GetRequiredService<PluginInstaller>();
                var installed = _serviceProvider!.GetRequiredService<PluginCatalog>().Plugins
                    .Where(x => x.Status == PluginStatus.Loaded && x.Source == PluginSource.Folder && installer.Manages(x.Folder))
                    .ToList();
                if (installed.Count == 0)
                    return;

                var result = await _serviceProvider!.GetRequiredService<PluginListService>().GetListAsync();
                if (result.Error != null)
                    return;

                var revocations = new PluginRevocations(result.Plugins);
                var revoked = installed
                    .Select(x => (Plugin: x, Reason: revocations.ReasonFor(x.Id, x.Version)))
                    .Where(x => x.Reason != null)
                    .ToList();
                if (revoked.Count == 0)
                    return;

                var localization = _serviceProvider!.GetRequiredService<LocalizationManager>();
                var lines = string.Join(Environment.NewLine, revoked.Select(x => $"{x.Plugin.Name} {x.Plugin.Version}: {x.Reason}"));
                _serviceProvider!.GetRequiredService<IStandardDialogs>()
                    .ShowDialogBox(string.Format(localization.Get("PluginRevoked.Message"), lines), localization.Get("PluginRevoked.Title"));
            }
            catch (Exception exception)
            {
                Logging.Create<App>().Here().Error(exception, "Checking for withdrawn plugins failed");
            }
        }

        void DispatcherUnhandledExceptionHandler(object sender, DispatcherUnhandledExceptionEventArgs args)
        {
            Logging.Create<App>().Here().Fatal(args.Exception.ToString());

            var exceptionService = _serviceProvider?.GetService<IStandardDialogs>();
            if (exceptionService != null)
               exceptionService.ShowExceptionWindow(args.Exception);   
            else
                MessageBox.Show(args.Exception.ToString(), "Error");

            args.Handled = true;

            // Nothing opens the main window after that. ShutdownMode is OnExplicitShutdown, so without this the process
            // would stay running with no window.
            if (_hasStartupFailed)
                Shutdown(1);
        }
    }
}
