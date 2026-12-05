using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using AssetEditor.Services;
using AssetEditor.UiCommands;
using AssetEditor.ViewModels;
using AssetEditor.Views;
using CommunityToolkit.Diagnostics;
using Editors.Audio.Shared.Storage;
using Editors.Ipc;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;
using Shared.Ui.Common;

namespace AssetEditor
{
    public partial class App : Application, IAssetEditorMain
    {
        IServiceProvider? _serviceProvider;
        AssetEditorIpcServer? _ipcServer;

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
            ApplicationStateRecorder.Initialize();
            PackFileLog.IsLoggingEnabled = false;

            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Current.DispatcherUnhandledException += new DispatcherUnhandledExceptionEventHandler(DispatcherUnhandledExceptionHandler);

            var forceValidateServiceScopes = Debugger.IsAttached;
            _serviceProvider = new DependencyInjectionConfig().Build(forceValidateServiceScopes);

            _ = _serviceProvider.GetRequiredService<RecentFilesTracker>(); // Force instance of the RecentFilesTracker
            _ = _serviceProvider.GetRequiredService<IScopeRepository>();  // Force instance of the IScopeRepository

            var uiCommandFactory = _serviceProvider.GetRequiredService<IUiCommandFactory>();

            var settingsService = _serviceProvider.GetRequiredService<ApplicationSettingsService>();
            settingsService.AllowSettingsUpdate = true;
            settingsService.Load();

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

            // Show the settings window if its the first time the tool is ran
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

            _ipcServer = _serviceProvider.GetRequiredService<AssetEditorIpcServer>();
            _ipcServer.Start();

            _ = CheckVersion(uiCommandFactory);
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
                var loadRes = containerLoader.CreateFromGameEnum(PackFileContainerType.Database, settingsService.CurrentSettings.CurrentGame);

                if (loadRes == null)
                    MessageBox.Show(Directory.Exists(gamePath)
                        ? $"Unable to load all CA packfiles in {gamePath}"
                        : $"The game folder '{gamePath}' does not exist, so no game packs were loaded. Set the right folder in Settings, then load them from File > Open Game files.");
                else
                {
                    packfileService.AddContainer(loadRes);
                    StartGameFilesAudioCacheBuild();
                }
            }
        }

        // Takes minutes after a game update, so don't block the main window. Audio tools wait for it or build it on first use.
        private void StartGameFilesAudioCacheBuild()
        {
            var scopeFactory = _serviceProvider!.GetRequiredService<IServiceScopeFactory>();
            _ = Task.Run(() =>
            {
                try
                {
                    // IAudioRepository is scoped; resolving it from the root provider fails when scope validation is on.
                    using var scope = scopeFactory.CreateScope();
                    scope.ServiceProvider.GetRequiredService<IAudioRepository>().EnsureGameFilesCache();
                }
                catch (Exception exception)
                {
                    Logging.Create<App>().Here().Warning($"Failed to build the game-files audio cache: {exception.Message}");
                }
            });
        }

        void ShowMainWindow()
        {
            var applicationSettingsService = _serviceProvider.GetRequiredService<ApplicationSettingsService>();
            ThemesController.SetTheme(applicationSettingsService.CurrentSettings.Theme);

            var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.DataContext = _serviceProvider.GetRequiredService<MainViewModel>();
            _ = _serviceProvider.GetRequiredService<PackChangedOnDiskChecker>(); // Checks open packs for outside changes whenever AE regains focus
            mainWindow.Closed += OnMainWindowClosed;
            mainWindow.Show();

            // Ensure the window doesn't cover up the windows bar
            mainWindow.MaxHeight = SystemParameters.MaximizedPrimaryScreenHeight;
            mainWindow.MaxWidth = SystemParameters.MaximizedPrimaryScreenWidth;

            if (applicationSettingsService.CurrentSettings.StartMaximised == true)
                SystemCommands.MaximizeWindow(mainWindow);
        }

       private void OnMainWindowClosed(object sender, EventArgs e)
        {
            _ipcServer?.Dispose();
            _ipcServer = null;

            foreach (Window window in Current.Windows)
                window.Close();
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _ipcServer?.Dispose();
            _ipcServer = null;
            base.OnExit(e);
        }


        private static async Task CheckVersion(IUiCommandFactory uiCommandFactory)
        {
            var newerReleases = await VersionChecker.GetNewerReleases();
            if (newerReleases != null)
                uiCommandFactory.Create<OpenUpdaterWindowCommand>(x => x.Configure(newerReleases)).Execute();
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

            // Building the services failed, so there's no main window and nothing to recover. ShutdownMode is
            // OnExplicitShutdown, so without this the process would stay running with no window.
            if (_serviceProvider == null)
                Shutdown(1);
        }
    }
}
