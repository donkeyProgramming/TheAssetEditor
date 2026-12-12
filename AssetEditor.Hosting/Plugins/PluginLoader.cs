using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace AssetEditor.Hosting.Plugins
{
    /// <summary>Registers plugins into the service collection one at a time, before the service provider is built, and
    /// keeps a <see cref="PluginRecord"/> for each. A plugin that throws while it registers, or that clashes with one
    /// registered before it (same plugin id, same editor id), is rolled back: the service collection goes back to
    /// exactly what it was before that plugin, and its editors and strings are dropped. Startup carries on without it.
    /// </summary>
    public sealed class PluginLoader
    {
        readonly ILogger _logger = Logging.Create<PluginLoader>();
        readonly IServiceCollection _services;
        readonly string _assetEditorVersion;
        readonly Func<PluginCandidate, AssetEditorPlugin> _loadFolderPlugin;

        // What the program registered before any other plugin: a plugin that registers one of these replaces it
        HashSet<ServiceDescriptor> _coreDescriptors = [];
        Dictionary<Type, ServiceDescriptor[]> _coreServices = [];

        // Service types the program asks for as a list. Registering one of these adds to what it has, and isn't flagged.
        readonly IReadOnlySet<Type> _extensionPoints;

        readonly List<PluginRecord> _records = [];
        readonly List<EditorInfo> _editors = [];
        readonly List<PanelRegistration> _panels = [];

        /// <param name="services">Holds the registrations of core and the program, and nothing of any plugin's yet.</param>
        /// <param name="assetEditorVersion">The running version, which built-in plugins have and folder plugins are
        /// compared against.</param>
        /// <param name="loadFolderPlugin">Loads a folder plugin's class. By default
        /// <see cref="FolderPluginAssemblies.Load"/>.</param>
        /// <param name="extensionPoints">The service types plugins are expected to add to; see
        /// <see cref="DependencyContainer.ExtensionPoints"/>.</param>
        public PluginLoader(IServiceCollection services, string assetEditorVersion, Func<PluginCandidate, AssetEditorPlugin>? loadFolderPlugin = null, IEnumerable<Type>? extensionPoints = null)
        {
            _services = services;
            _assetEditorVersion = assetEditorVersion;
            _loadFolderPlugin = loadFolderPlugin ?? FolderPluginAssemblies.Load;
            _extensionPoints = (extensionPoints ?? []).ToHashSet();
            TreatRegisteredAsCore();
        }

        /// <summary>Warns about later plugins that replace or remove anything registered so far. The constructor does this
        /// for core's services; call it again after registering the plugins inside the exe, which every other plugin builds
        /// on.</summary>
        public void TreatRegisteredAsCore()
        {
            _coreDescriptors = new HashSet<ServiceDescriptor>(_services, ReferenceEqualityComparer.Instance);
            _coreServices = _services
                .Where(x => x.IsKeyedService == false)
                .GroupBy(x => x.ServiceType)
                .ToDictionary(x => x.Key, x => x.ToArray());
        }

        public IReadOnlyList<PluginRecord> Records => _records;

        /// <summary>Every editor of the plugins that loaded, in registration order.</summary>
        public IReadOnlyList<EditorInfo> Editors => _editors;

        public PluginCatalog CreateCatalog() => new([.. _records]);

        /// <summary>Registers a plugin inside AssetEditor's exe, or one a test chose.</summary>
        public PluginRecord RegisterBuiltIn(AssetEditorPlugin plugin)
        {
            string id, name;
            try
            {
                (id, name) = (plugin.Info.Id, plugin.Info.Name);
            }
            catch (Exception e)
            {
                return Fail(new PluginRecord(plugin.GetType().Assembly.GetName().Name ?? plugin.GetType().Name, plugin.GetType().Name, _assetEditorVersion, null, PluginSource.BuiltIn, null, PluginStatus.Failed),
                    $"Reading its {nameof(AssetEditorPlugin.Info)} failed: {e.Message}", e);
            }

            var record = WithAssemblyMetadata(new PluginRecord(id, name, _assetEditorVersion, null, PluginSource.BuiltIn, null, PluginStatus.Loaded), plugin.GetType().Assembly);
            return Register(plugin, record);
        }

        /// <summary>Records a built-in plugin that couldn't be created, such as one whose constructor threw.</summary>
        public PluginRecord RecordBuiltInFailure(string assemblyName, Exception exception)
        {
            var record = new PluginRecord(assemblyName, assemblyName, _assetEditorVersion, null, PluginSource.BuiltIn, null, PluginStatus.Failed);
            return Fail(record, exception.Message, exception);
        }

        /// <summary>Registers the plugins found in folders, after those registered before: each after the plugins it
        /// depends on, otherwise in the order given. The first of two plugins with the same id wins.</summary>
        /// <param name="disabled">Ids turned off in Settings > Plugins. Their code isn't loaded.</param>
        /// <param name="source"><see cref="PluginSource.BuiltIn"/> for the plugins in AssetEditor's own Plugins folder,
        /// which have its version, and which the user's plugins may depend on.</param>
        /// <param name="revokedReason">Why a plugin was withdrawn from the online list, or null if it wasn't. A withdrawn
        /// plugin's code isn't loaded.</param>
        /// <param name="notLoadedReason">Set when AssetEditor was started without these plugins: none of them is loaded,
        /// and each says this.</param>
        public void RegisterFolderPlugins(IReadOnlyList<PluginCandidate> candidates, IReadOnlySet<string> disabled, PluginSource source = PluginSource.Folder,
            Func<PluginCandidate, string?>? revokedReason = null, string? notLoadedReason = null)
        {
            PluginRecord FolderRecord(PluginCandidate candidate) => CreateFolderRecord(candidate, source);

            var byId = new Dictionary<string, PluginCandidate>(StringComparer.OrdinalIgnoreCase);
            var results = new Dictionary<PluginCandidate, PluginRecord>();
            var visiting = new List<PluginCandidate>();

            foreach (var candidate in candidates)
            {
                if (candidate.Manifest == null)
                {
                    results[candidate] = Fail(FolderRecord(candidate), $"Its {PluginManifest.FileName} couldn't be read: {candidate.Error}");
                    continue;
                }

                var earlier = _records.FirstOrDefault(x => string.Equals(x.Id, candidate.Id, StringComparison.OrdinalIgnoreCase) && x.Source == PluginSource.BuiltIn);
                if (earlier != null)
                {
                    results[candidate] = Fail(FolderRecord(candidate), $"A built-in plugin already has the id '{candidate.Id}'");
                    continue;
                }

                if (byId.TryGetValue(candidate.Id, out var first))
                {
                    results[candidate] = Fail(FolderRecord(candidate), $"Another plugin with the id '{candidate.Id}' was found first, in {first.Folder}");
                    continue;
                }

                byId[candidate.Id] = candidate;
            }

            foreach (var candidate in candidates)
                Resolve(candidate);

            PluginRecord Resolve(PluginCandidate candidate)
            {
                if (results.TryGetValue(candidate, out var done))
                    return done;

                if (visiting.Contains(candidate))
                {
                    var cycle = visiting.Skip(visiting.IndexOf(candidate)).Select(x => x.Id).Append(candidate.Id);
                    return results[candidate] = Fail(FolderRecord(candidate), $"It depends on itself: {string.Join(" → ", cycle)}");
                }

                var manifest = candidate.Manifest!;
                if (revokedReason?.Invoke(candidate) is { } reason)
                    return results[candidate] = Add(FolderRecord(candidate) with { Status = PluginStatus.Revoked, Message = $"Withdrawn from the plugin list, so it isn't loaded: {reason}" });
                if (notLoadedReason != null)
                    return results[candidate] = Add(FolderRecord(candidate) with { Status = PluginStatus.Disabled, Message = notLoadedReason });
                if (disabled.Contains(manifest.Id))
                    return results[candidate] = Add(FolderRecord(candidate) with { Status = PluginStatus.Disabled, Message = "Turned off in Settings > Plugins" });

                visiting.Add(candidate);
                try
                {
                    foreach (var dependencyId in manifest.DependsOn)
                    {
                        var dependency = FindDependency(dependencyId);

                        // A cycle back to this plugin failed it while its dependency was being resolved
                        if (results.TryGetValue(candidate, out var failedInCycle))
                            return failedInCycle;

                        if (dependency == null)
                            return results[candidate] = Fail(FolderRecord(candidate), $"It needs the plugin '{dependencyId}', which isn't installed");

                        if (dependency.Status == PluginStatus.Disabled)
                            return results[candidate] = Add(FolderRecord(candidate) with { Status = PluginStatus.Disabled, Message = $"It needs the plugin '{dependency.Name}', which is turned off" });
                        if (dependency.Status == PluginStatus.Revoked)
                            return results[candidate] = Add(FolderRecord(candidate) with { Status = PluginStatus.Disabled, Message = $"It needs the plugin '{dependency.Name}', which was withdrawn from the plugin list" });
                        if (dependency.Status == PluginStatus.Failed)
                            return results[candidate] = Fail(FolderRecord(candidate), $"It needs the plugin '{dependency.Name}', which failed to load");
                    }
                }
                finally
                {
                    visiting.Remove(candidate);
                }

                return results[candidate] = LoadAndRegister(candidate, FolderRecord(candidate));
            }

            PluginRecord? FindDependency(string id)
            {
                if (byId.TryGetValue(id, out var folderPlugin))
                    return Resolve(folderPlugin);
                return _records.FirstOrDefault(x => x.Source == PluginSource.BuiltIn && string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            }
        }

        PluginRecord LoadAndRegister(PluginCandidate candidate, PluginRecord record)
        {
            var manifest = candidate.Manifest!;
            if (SameVersion(manifest.AssetEditorVersion, _assetEditorVersion) == false)
                record = record with { Warnings = [$"Built for AssetEditor {manifest.AssetEditorVersion}; this is {_assetEditorVersion}. If it misbehaves, it may need a rebuild."] };

            AssetEditorPlugin plugin;
            try
            {
                plugin = _loadFolderPlugin(candidate);
                var id = plugin.Info.Id;
                if (string.Equals(id, manifest.Id, StringComparison.Ordinal) == false)
                    return Fail(record, $"Its {PluginManifest.FileName} has the id '{manifest.Id}', but its plugin class says '{id}'");
            }
            catch (Exception e)
            {
                return Fail(record, $"Loading it failed: {e.Message}", e);
            }

            return Register(plugin, record);
        }

        PluginRecord Register(AssetEditorPlugin plugin, PluginRecord record)
        {
            if (_records.Any(x => x.Status == PluginStatus.Loaded && string.Equals(x.Id, record.Id, StringComparison.OrdinalIgnoreCase)))
                return Fail(record, $"A plugin with the id '{record.Id}' is already loaded");

            var snapshot = _services.ToArray();
            try
            {
                plugin.ConfigureServices(_services);

                var registrar = new PluginRegistrar(_services, record.Id, plugin.GetType().Assembly.GetName().Name);
                plugin.Register(registrar);

                foreach (var editor in registrar.Editors)
                {
                    if (_editors.Any(x => x.Id == editor.Id) || registrar.Editors.Count(x => x.Id == editor.Id) > 1)
                        throw new InvalidOperationException($"The editor id '{editor.Id.Value}' is already used by another editor");
                }

                var takenPanel = registrar.Panels.FirstOrDefault(x => _panels.Any(p => p.Id == x.Id));
                if (takenPanel != null)
                    throw new InvalidOperationException($"The panel id '{takenPanel.Id}' is already used by another panel");

                _services.AddSingleton(new LanguageResources(record.Id, plugin.GetType().Assembly));

                var warnings = record.Warnings.Concat(CoreServiceWarnings(snapshot)).Concat(ShortcutWarnings(registrar.MenuItems)).ToList();
                foreach (var warning in warnings)
                    _logger.Here().Warning($"Plugin '{record.Id}': {warning}");

                _editors.AddRange(registrar.Editors);
                _panels.AddRange(registrar.Panels);
                _logger.Here().Information($"Plugin '{record.Id}' {record.Version} ({record.Source}) registered");
                return Add(record with { Status = PluginStatus.Loaded, Warnings = warnings, Editors = [.. registrar.Editors], MenuItems = [.. registrar.MenuItems], HasSettingsPage = registrar.SettingsPage != null, Assembly = plugin.GetType().Assembly, Panels = [.. registrar.Panels] });
            }
            catch (Exception e)
            {
                Restore(snapshot);
                return Fail(record, e.Message, e);
            }
        }

        // The plugin's menu items that don't get the shortcut they asked for, because core or an item registered before
        // has it. MainMenuRegistry makes the same choice over all the items.
        IEnumerable<string> ShortcutWarnings(IReadOnlyList<MainMenuItemRegistration> items)
        {
            if (items.All(x => x.Shortcut == null))
                return [];

            var earlier = _records.Where(x => x.Status == PluginStatus.Loaded).SelectMany(x => x.MenuItems);
            var resolved = MainMenuShortcuts.Resolve(earlier.Concat(items));
            return items.Select(x => resolved.TryGetValue(x, out var reason) ? reason : null).OfType<string>();
        }

        void Restore(ServiceDescriptor[] snapshot)
        {
            _services.Clear();
            foreach (var descriptor in snapshot)
                _services.Add(descriptor);
        }

        // A plugin may add to the lists core reads (the extension points, and any type core itself registers more than
        // once). Registering a type core registers once makes the plugin's the one everybody gets, since the last
        // registration wins; removing one of core's takes it away. Both are worth a look. Registering the same class
        // with the same lifetime as core does changes nothing, so it isn't flagged.
        IEnumerable<string> CoreServiceWarnings(ServiceDescriptor[] before)
        {
            var beforeSet = new HashSet<ServiceDescriptor>(before, ReferenceEqualityComparer.Instance);
            var after = new HashSet<ServiceDescriptor>(_services, ReferenceEqualityComparer.Instance);

            var replaced = _services
                .Where(x => beforeSet.Contains(x) == false && x.IsKeyedService == false && ReplacesCoreService(x))
                .Select(x => x.ServiceType)
                .Distinct()
                .Select(x => $"It registers {x.FullName}, which AssetEditor already provides, so its own replaces AssetEditor's");

            var removed = before
                .Where(x => after.Contains(x) == false && _coreDescriptors.Contains(x))
                .Select(x => x.ServiceType)
                .Distinct()
                .Select(x => $"It removes AssetEditor's registration of {x.FullName}");

            return replaced.Concat(removed).ToList();
        }

        bool ReplacesCoreService(ServiceDescriptor added)
        {
            if (_extensionPoints.Contains(added.ServiceType))
                return false;
            if (_coreServices.TryGetValue(added.ServiceType, out var core) == false || core.Length != 1)
                return false;

            var same = added.Lifetime == core[0].Lifetime && added.ImplementationType != null && added.ImplementationType == core[0].ImplementationType;
            return same == false;
        }

        // A built-in plugin is part of AssetEditor, so it has AssetEditor's version rather than its project's
        PluginRecord CreateFolderRecord(PluginCandidate candidate, PluginSource source)
        {
            var manifest = candidate.Manifest;
            var version = source == PluginSource.BuiltIn ? _assetEditorVersion : manifest?.Version ?? "?";
            return new PluginRecord(candidate.Id, manifest?.Name ?? candidate.Id, version, manifest?.AssetEditorVersion, source, candidate.Folder, PluginStatus.Loaded)
            {
                Description = NullIfBlank(manifest?.Description),
                Author = NullIfBlank(manifest?.Author),
                HelpPage = ResolveHelpPage(manifest?.HelpPage, candidate.Folder, source == PluginSource.BuiltIn ? AppContext.BaseDirectory : null),
                DependsOn = manifest?.DependsOn ?? [],
            };
        }

        // A plugin with no plugin.json, one inside the exe or one a test chose, carries the same fields as assembly
        // metadata: Editors/Plugin.props writes both from the csproj's PluginDescription, PluginAuthor and PluginHelpPage
        static PluginRecord WithAssemblyMetadata(PluginRecord record, System.Reflection.Assembly assembly)
        {
            var metadata = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
                .Cast<System.Reflection.AssemblyMetadataAttribute>()
                .GroupBy(x => x.Key)
                .ToDictionary(x => x.Key, x => x.First().Value);
            string? Get(string key) => NullIfBlank(metadata.GetValueOrDefault(key));

            return record with
            {
                Description = Get(PluginMetadataKeys.Description),
                Author = Get(PluginMetadataKeys.Author),
                // Relative to the plugin's own folder, as in plugin.json. One inside the single-file exe has no Location.
                HelpPage = ResolveHelpPage(Get(PluginMetadataKeys.HelpPage), string.IsNullOrEmpty(assembly.Location) ? AppContext.BaseDirectory : System.IO.Path.GetDirectoryName(assembly.Location)!, AppContext.BaseDirectory),
            };
        }

        // Settings > Plugins opens the help page with the shell, which would run a program, so only documents get through
        static readonly string[] s_helpPageExtensions = [".html", ".htm", ".md", ".txt", ".pdf"];

        /// <summary>A web address stays as it is; anything else is a path relative to <paramref name="folder"/>, which
        /// must be a document in <paramref name="allowedRoot"/>. Null if it's neither.</summary>
        /// <param name="allowedRoot">Where the page may be: the plugin's own folder, unless it's built in, when it's
        /// AssetEditor's folder, whose docs the built-in plugins point at.</param>
        public static string? ResolveHelpPage(string? helpPage, string folder, string? allowedRoot = null)
        {
            if (string.IsNullOrWhiteSpace(helpPage))
                return null;
            if (Uri.TryCreate(helpPage, UriKind.Absolute, out var uri) && uri.IsFile == false)
                return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps ? helpPage : null;
            try
            {
                var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, helpPage));
                var root = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(allowedRoot ?? folder)) + System.IO.Path.DirectorySeparatorChar;
                if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase) == false)
                    return null;
                if (s_helpPageExtensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) == false)
                    return null;
                return path;
            }
            catch (Exception)
            {
                return null;
            }
        }

        static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        PluginRecord Fail(PluginRecord record, string message, Exception? exception = null)
        {
            if (exception != null)
                _logger.Here().Error(exception, $"Plugin '{record.Id}' ({record.Source}{(record.Folder == null ? "" : ", " + record.Folder)}) failed and was skipped: {message}");
            else
                _logger.Here().Error($"Plugin '{record.Id}' ({record.Source}{(record.Folder == null ? "" : ", " + record.Folder)}) failed and was skipped: {message}");
            return Add(record with { Status = PluginStatus.Failed, Message = message });
        }

        PluginRecord Add(PluginRecord record)
        {
            _records.Add(record);
            if (record.Status == PluginStatus.Disabled)
                _logger.Here().Information($"Plugin '{record.Id}' not loaded: {record.Message}");
            else if (record.Status == PluginStatus.Revoked)
                _logger.Here().Warning($"Plugin '{record.Id}' {record.Version} not loaded: {record.Message}");
            return record;
        }

        /// <summary>Compares versions by their numbers, so "0.79" and "0.79.0" are the same.</summary>
        public static bool SameVersion(string a, string b)
        {
            if (Version.TryParse(a, out var va) && Version.TryParse(b, out var vb))
                return Normalise(va) == Normalise(vb);
            return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

            static Version Normalise(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
        }
    }
}
