using System.Windows;
using DawnOfWar4.AssetPipeline;
using Microsoft.Win32;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Commands;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Plugins;
using Shared.Core.Settings;
using Shared.Core.Services;
using Editors.KitbasherEditor;

namespace Editors.DawnOfWar4Reference;

internal sealed class AddD4ReferenceCommand(
    ApplicationSettingsService settingsService,
    D4ReferenceMountService mountService,
    ILongRunningTaskRunner tasks) : IAeCommand
{
    public async void Execute()
    {
        var dialog = new OpenFolderDialog { Title = "Select Dawn of War IV installation folder", InitialDirectory = settingsService.GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference").GameInstallPath };
        if (dialog.ShowDialog() != true)
            return;

        var settings = settingsService.GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference");
        try
        {
            await mountService.MountAsync(dialog.FolderName, tasks);
            settings.GameInstallPath = dialog.FolderName;
            settingsService.Save();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(e.Message, "Dawn of War IV Reference", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}

internal sealed class RefreshD4ReferenceCommand(D4ReferenceMountService mountService, ILongRunningTaskRunner tasks) : IAeCommand
{
    public async void Execute()
    {
        try { await mountService.RefreshAsync(tasks); }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(e.Message, "Dawn of War IV Reference", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}

internal sealed class RemoveD4ReferenceCommand(D4ReferenceMountService mountService) : IAeCommand
{
    public void Execute() => mountService.Unmount();
}

internal sealed class D4ReferenceMountService : IDisposable
{
    private readonly IPackFileService _packFiles;
    private readonly ApplicationSettingsService _settings;
    private readonly IGlobalEventHub _events;
    private readonly Serilog.ILogger _logger = global::Shared.CoreLog.Logging.Create<D4ReferenceMountService>();
    private IPackFileContainer? _mounted;
    private CancellationTokenSource? _refresh;
    public string? MountedGameRoot { get; private set; }

    public D4ReferenceMountService(IPackFileService packFiles, ApplicationSettingsService settings, IGlobalEventHub events)
    {
        _packFiles = packFiles;
        _settings = settings;
        _events = events;
        _events.Register<global::Shared.Core.PackFiles.Events.PackFileContainerRemovedEvent>(this, e =>
        {
            if (ReferenceEquals(_mounted, e.Container))
            {
                _mounted = null;
                MountedGameRoot = null;
            }
        });
    }

    public async Task MountAsync(string gameRoot, ILongRunningTaskRunner tasks)
    {
        if (string.IsNullOrWhiteSpace(gameRoot))
            throw new InvalidOperationException("Select a Dawn of War IV installation directory first.");
        _refresh?.Cancel();
        var refresh = new CancellationTokenSource();
        _refresh = refresh;
        var filterPath = D4ReferencePaths.TreeFilterPath;
        D4TreeViewFilter.CreateDefaultFile(filterPath);
        var filter = D4TreeViewFilter.Load(filterPath, message => _logger.Warning("{Message}", message));
        IReadOnlyList<NewPackFileEntry> descriptors;
        try
        {
            var result = await tasks.RunAsync("Indexing Dawn of War IV reference assets", async (progress, token) =>
            {
                using var combined = CancellationTokenSource.CreateLinkedTokenSource(token, refresh.Token);
                return await Task.Run(() =>
                {
                    combined.Token.ThrowIfCancellationRequested();
                    var root = Path.GetFullPath(gameRoot);
                    if (!File.Exists(Path.Combine(root, "Addressables", "Base", "catalog_base.bin")))
                        throw new FileNotFoundException("Could not find Addressables\\Base\\catalog_base.bin in the selected installation.");
                    return D4ReferenceTreeBuilder.Build(root, filter, combined.Token, progress, message => _logger.Warning("{Message}", message));
                }, combined.Token);
            });
            if (result.Status == TaskRunStatus.Cancelled)
                throw new OperationCanceledException();
            if (!result.IsCompleted)
                throw new InvalidOperationException("Dawn of War IV indexing failed.", result.Exception);
            descriptors = result.Value ?? throw new InvalidOperationException("Dawn of War IV indexing returned no result.");
            refresh.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_refresh, refresh))
                throw new OperationCanceledException();
        }
        finally
        {
            if (ReferenceEquals(_refresh, refresh))
                _refresh = null;
            refresh.Dispose();
        }
        var fullGameRoot = Path.GetFullPath(gameRoot);
        var id = $"{fullGameRoot}|{File.GetLastWriteTimeUtc(Path.Combine(fullGameRoot, "Addressables", "Base", "catalog_base.bin")).Ticks}";
        var replacement = _packFiles.MountVirtualContainer(new VirtualPackFileContainerOptions(
            "Dawn of War IV — REFERENCE",
            PackFileContainerType.ExternalReference,
            IsReadOnly: true,
            ShowInFileExplorer: true,
            Files: descriptors));
        var previous = _mounted;
        if (previous != null)
        {
            _packFiles.UnmountVirtualContainer(previous);
            if (_packFiles.GetAllPackfileContainers().Contains(previous))
            {
                _packFiles.UnmountVirtualContainer(replacement);
                throw new InvalidOperationException("The previous reference source could not be removed; the refresh was cancelled.");
            }
        }
        _mounted = replacement;
        MountedGameRoot = fullGameRoot;
        _logger.Information("Mounted Dawn of War IV reference source {InstallKey} with {FileCount} descriptors.", id, descriptors.Count);
    }

    public Task RefreshAsync(ILongRunningTaskRunner tasks)
    {
        var path = _settings.GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference").GameInstallPath;
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Set the Dawn of War IV installation directory in Plugin Settings first.");
        return MountAsync(path, tasks);
    }

    public void Unmount()
    {
        _refresh?.Cancel();
        if (_mounted == null)
            return;
        _packFiles.UnmountVirtualContainer(_mounted);
    }

    public void Dispose()
    {
        Unmount();
        _events.UnRegister(this);
    }
}

internal sealed class D4ReferenceStartupTask(D4ReferenceMountService service, ApplicationSettingsService settings, ILongRunningTaskRunner tasks) : IStartupTask
{
    private readonly Serilog.ILogger _logger = global::Shared.CoreLog.Logging.Create<D4ReferenceStartupTask>();
    public async void Run()
    {
        var pluginSettings = settings.GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference");
        if (!pluginSettings.AutoMountOnStartup || string.IsNullOrWhiteSpace(pluginSettings.GameInstallPath))
            return;
        try { await service.MountAsync(pluginSettings.GameInstallPath, tasks); }
        catch (OperationCanceledException) { }
        catch (Exception e) { _logger.Warning(e, "Could not automatically mount Dawn of War IV reference data."); }
    }
}

internal sealed class OpenD4MeshCommand(
    IPackFileService packFiles,
    OpenEditorCommand openEditor,
    IEditorManager editorManager,
    D4ReferenceMountService mountService,
    ApplicationSettingsService settings) : IFileOpenInterceptor
{
    public bool CanOpen(PackFile file, string fullPath) => string.Equals(file.Extension, ".d4mesh", StringComparison.OrdinalIgnoreCase);

    public bool TryOpen(PackFile file, string fullPath)
    {
        VirtualContainerLease? lease = null;
        try
        {
            var descriptor = D4ReferenceAssetDescriptor.Deserialize(file.DataSource.ReadData());
            if (descriptor.Version != 1 || descriptor.TypeName != "Mesh" || descriptor.Id.ClassId != 43)
                throw new InvalidDataException("The selected Dawn of War IV mesh descriptor is invalid or unsupported.");
            var gameRoot = mountService.MountedGameRoot ?? settings.GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference").GameInstallPath;
            if (string.IsNullOrWhiteSpace(gameRoot))
                throw new InvalidOperationException("The source installation is no longer mounted. Set its path in Plugin Settings and refresh.");
            using var scanner = new D4UnityAssetScanner();
            var mesh = scanner.ReadMesh(gameRoot, descriptor.Id);
            var bytes = D4Rmv2Converter.ConvertStaticMesh(mesh);
            var safeName = string.Concat(mesh.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var generated = PackFile.CreateFromBytes($"{safeName}.rigid_model_v2", bytes);
            var container = packFiles.MountVirtualContainer(new VirtualPackFileContainerOptions(
                $"DOW4 transient model {Guid.NewGuid():N}",
                PackFileContainerType.Transient,
                IsReadOnly: true,
                ShowInFileExplorer: false,
                Files: [new NewPackFileEntry($"d4-transient\\{Guid.NewGuid():N}", generated)]));
            lease = new VirtualContainerLease(packFiles, container);
            var opened = openEditor.Execute(generated, KitbasherPlugin.KitbashEditor);
            if (opened == null)
            {
                lease.Dispose();
                return true;
            }
            editorManager.AttachCloseLease(opened, lease);
            return true;
        }
        catch
        {
            lease?.Dispose();
            throw;
        }
    }
}

internal static class D4ReferencePaths
{
    public static string PluginDataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AssetEditor", "Plugins", "dawn-of-war-4-reference");
    public static string TreeFilterPath => Path.Combine(PluginDataDirectory, "TreeViewFilter.txt");
}

internal sealed class VirtualContainerLease(IPackFileService packFiles, IPackFileContainer container) : IDisposable
{
    private bool _disposed;
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        packFiles.UnmountVirtualContainer(container);
    }
}
