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
    ILongRunningTaskRunner tasks,
    IStandardDialogs dialogs,
    LocalizationManager localization) : IAeCommand
{
    public async void Execute()
    {
        var dialog = new OpenFolderDialog { Title = localization.Get("DawnOfWar4Reference.SelectInstallation"), InitialDirectory = settingsService.GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference").GameInstallPath };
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
        catch (Exception e) { dialogs.ShowDialogBox(e.Message, localization.Get("DawnOfWar4Reference.ErrorTitle")); }
    }
}

internal sealed class RefreshD4ReferenceCommand(
    D4ReferenceMountService mountService,
    ILongRunningTaskRunner tasks,
    IStandardDialogs dialogs,
    LocalizationManager localization) : IAeCommand
{
    public async void Execute()
    {
        try { await mountService.RefreshAsync(tasks); }
        catch (OperationCanceledException) { }
        catch (Exception e) { dialogs.ShowDialogBox(e.Message, localization.Get("DawnOfWar4Reference.ErrorTitle")); }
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
    private readonly Serilog.ILogger _logger = global::Shared.CoreLog.Logging.Create<D4ReferenceMountService>();
    private IPackFileContainer? _mounted;
    private CancellationTokenSource? _refresh;
    public string? MountedGameRoot { get; private set; }

    public D4ReferenceMountService(IPackFileService packFiles, ApplicationSettingsService settings)
    {
        _packFiles = packFiles;
        _settings = settings;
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
        var fullGameRoot = Path.GetFullPath(gameRoot);
        var catalogPath = Path.Combine(fullGameRoot, "Addressables", "Base", "catalog_base.bin");
        var cachePath = D4ReferencePaths.DescriptorCachePath;
        var cacheKey = $"{fullGameRoot}|{File.GetLastWriteTimeUtc(catalogPath).Ticks}|{filterPath}|{File.GetLastWriteTimeUtc(filterPath).Ticks}|cache-v1";
        IReadOnlyList<NewPackFileEntry>? descriptors;
        try
        {
            descriptors = D4ReferenceTreeBuilder.TryLoadCache(cachePath, cacheKey);
            if (descriptors == null)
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
                D4ReferenceTreeBuilder.SaveCache(cachePath, cacheKey, descriptors);
            }
        }
        finally
        {
            if (ReferenceEquals(_refresh, refresh))
                _refresh = null;
            refresh.Dispose();
        }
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
    ApplicationSettingsService settings,
    IStandardDialogs dialogs,
    LocalizationManager localization) : IFileOpenInterceptor
{
    public bool CanOpen(PackFile file, string fullPath) => file.Extension is ".d4mesh" or ".d4hierarchy";

    public bool TryOpen(PackFile file, string fullPath)
    {
        VirtualContainerLease? lease = null;
        try
        {
            var descriptor = D4ReferenceAssetDescriptor.Deserialize(file.DataSource.ReadData());
            if (descriptor.Version != 1 || descriptor.Id.ClassId != 43)
                throw new InvalidDataException("The selected Dawn of War IV mesh/hierarchy descriptor is invalid or unsupported.");

            if (descriptor.TypeName == "Hierarchy")
            {
                var hierarchyGameRoot = mountService.MountedGameRoot ?? settings.GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference").GameInstallPath;
                if (string.IsNullOrWhiteSpace(hierarchyGameRoot))
                    throw new InvalidOperationException("The source installation is no longer mounted. Set its path in Plugin Settings and refresh.");
                using var hierarchyScanner = new D4VisualHierarchyScanner();
                var hierarchy = hierarchyScanner.FindHierarchyAcrossBundles(hierarchyGameRoot, descriptor.Id);
                var message = hierarchy.Usages.Count == 0
                    ? string.Join("\n", hierarchy.Diagnostics)
                    : $"Resolved {hierarchy.Usages.Count} renderer usage(s).\n" + string.Join("\n", hierarchy.Usages.Select(x => $"{x.GameObjectName} <- {x.RendererId.StableId}"));
                dialogs.ShowDialogBox(message, "Dawn of War IV Hierarchy");
                return true;
            }

            if (descriptor.TypeName != "Mesh")
                throw new InvalidDataException("The selected Dawn of War IV hierarchy or mesh descriptor is unsupported.");

            var gameRoot = mountService.MountedGameRoot ?? settings.GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference").GameInstallPath;
            if (string.IsNullOrWhiteSpace(gameRoot))
                throw new InvalidOperationException("The source installation is no longer mounted. Set its path in Plugin Settings and refresh.");
            using var scanner = new D4UnityAssetScanner();
            D4UnityMeshData mesh;
            try
            {
                mesh = scanner.ReadMesh(gameRoot, descriptor.Id);
            }
            catch (NotSupportedException exception) when (exception.Message.Contains("skinning", StringComparison.OrdinalIgnoreCase))
            {
                var prompt = localization.Get("DawnOfWar4Reference.GeometryOnlyPrompt").Replace("{0}", exception.Message);
                if (dialogs.ShowYesNoBox(prompt, localization.Get("DawnOfWar4Reference.GeometryOnlyTitle")) != ShowMessageBoxResult.OK)
                    return true;
                mesh = scanner.ReadMesh(gameRoot, descriptor.Id, allowGeometryOnly: true);
            }
            catch (NotSupportedException exception)
            {
                dialogs.ShowDialogBox(exception.Message, localization.Get("DawnOfWar4Reference.ErrorTitle"));
                return true;
            }
            catch (InvalidDataException exception)
            {
                lease?.Dispose();
                dialogs.ShowDialogBox(exception.Message, localization.Get("DawnOfWar4Reference.ErrorTitle"));
                return true;
            }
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
    public static string DescriptorCachePath => Path.Combine(PluginDataDirectory, "Descriptors.cache.json");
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
