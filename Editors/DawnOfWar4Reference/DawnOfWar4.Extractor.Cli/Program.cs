using System.Text.Json;
using DawnOfWar4.AssetPipeline;

return await Cli.RunAsync(args);

internal static class Cli
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
        {
            PrintUsage();
            return Task.FromResult(args.Length == 0 ? 2 : 0);
        }

        try
        {
            var command = args[0];
            var options = ParseOptions(args.Skip(1).ToArray());
            if (command == "inspect-bundle")
            {
                if (!options.TryGetValue("bundle", out var bundlePath))
                    throw new ArgumentException("Required option --bundle was not provided.");
                Console.WriteLine(JsonSerializer.Serialize(UnityBundleInspector.Inspect(bundlePath), JsonOptions));
                return Task.FromResult(0);
            }
            if (!options.TryGetValue("game-root", out var gameRoot))
                throw new ArgumentException("Required option --game-root was not provided.");

            var installation = InstallationInspector.Inspect(gameRoot);
            return Task.FromResult(command switch
            {
                "inspect" => Inspect(installation),
                "list-catalog" => ListCatalog(installation, options),
                "resolve-catalog" => ResolveCatalog(installation, options),
                "list-meshes" => ListMeshes(installation, options),
                "extract-mesh" => ExtractMesh(installation, options),
                "hierarchy" => Hierarchy(installation, options),
                _ => throw new ArgumentException($"Unknown command: {command}")
            });
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"error: {exception}");
            return Task.FromResult(1);
        }
    }

    private static int Inspect(D4InstallationInfo installation)
    {
        Console.WriteLine(JsonSerializer.Serialize(installation, JsonOptions));
        var catalog = D4AddressablesCatalog.Inspect(installation.GameRoot);
        Console.WriteLine("\nAddressables binary catalog:");
        Console.WriteLine(JsonSerializer.Serialize(catalog, JsonOptions));
        Console.WriteLine("Catalog key and location queries are available through list-catalog and resolve-catalog.");
        return 0;
    }

    private static int ListMeshes(D4InstallationInfo installation, IReadOnlyDictionary<string, string> options)
    {
        options.TryGetValue("name", out var query);
        var source = options.TryGetValue("all-bundles", out var allBundles) && bool.TryParse(allBundles, out var includeAll) && includeAll
            ? D4BundleScanSource.AllPhysicalBundles
            : D4BundleScanSource.Catalog;
        using var scanner = new D4UnityAssetScanner(message => Console.Error.WriteLine($"warning: {message}"));
        var meshes = scanner.FindAssets(installation.GameRoot, D4AssetTypes.Mesh, cancellationToken: default, source: source)
            .Where(x => query == null || x.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(x => new D4MeshAsset(x.Id, x.Name, x.Id.PathId,
                Path.GetFullPath(Path.Combine(installation.GameRoot, x.Id.BundleRelativePath)), x.Id.SerializedFileName))
            .ToArray();
        Console.Error.WriteLine(source == D4BundleScanSource.Catalog
            ? "Mesh listing requested catalog selection; incomplete mapping falls back to all physical bundles with a warning."
            : "Mesh listing scans all physical Addressables bundles by explicit request.");
        if (meshes.Length == 0)
        {
            Console.WriteLine(query == null ? "No Mesh objects were found in supported bundles." : $"No mesh matched '{query}'.");
            return 0;
        }

        foreach (var mesh in meshes)
            Console.WriteLine($"{mesh.Id.StableId}\t{mesh.Name}\t{Path.GetRelativePath(installation.GameRoot, mesh.BundlePath)}");
        Console.Error.WriteLine($"Found {meshes.Length} mesh(es). Use the stable ID column with extract-mesh.");
        return 0;
    }

    private static int ListCatalog(D4InstallationInfo installation, IReadOnlyDictionary<string, string> options)
    {
        using var scanner = new D4UnityAssetScanner(message => Console.Error.WriteLine($"warning: {message}"));
        var selection = scanner.SelectCatalogBundles(installation.GameRoot);
        var catalog = D4BinaryCatalogV2.Parse(File.ReadAllBytes(selection.CatalogPath));
        var summary = new
        {
            selection.CatalogPath,
            KeyCount = catalog.Keys.Count,
            ReachableLocationCount = catalog.Locations.Count,
            BundleInternalIdCount = selection.CatalogBundleInternalIdCount,
            ResolvedBundleCount = selection.BundlePaths.Count,
            UnresolvedBundleInternalIds = selection.UnresolvedInternalIds,
            selection.PhysicalBundleCount,
            selection.UnlistedPhysicalBundleCount,
            Keys = options.TryGetValue("key", out var query)
                ? catalog.FindStringKeys(query).Select(key => new
                {
                    key.Type,
                    key.Value,
                    Locations = key.LocationOffsets.Select(offset => FormatLocation(RequireLocation(catalog, offset), catalog)).ToArray()
                }).ToArray()
                : null
        };
        Console.WriteLine(JsonSerializer.Serialize(summary, JsonOptions));
        return 0;
    }

    private static int ResolveCatalog(D4InstallationInfo installation, IReadOnlyDictionary<string, string> options)
    {
        if (!options.TryGetValue("key", out var keyText))
            throw new ArgumentException("Required option --key was not provided.");

        using var scanner = new D4UnityAssetScanner();
        var selection = scanner.SelectCatalogBundles(installation.GameRoot);
        var catalog = D4BinaryCatalogV2.Parse(File.ReadAllBytes(selection.CatalogPath));
        var matches = catalog.FindStringKeys(keyText).ToArray();
        if (matches.Length == 0)
        {
            Console.Error.WriteLine($"No catalog string key matched '{keyText}'.");
            return 2;
        }

        var results = matches.Select(key => new
        {
            key.Type,
            key.Value,
            Locations = key.LocationOffsets.Select(offset => catalog.GetDependencyClosure(offset).Select(location =>
            {
                var locationInfo = location;
                var bundleInternalId = location.InternalId != null && selection.ResolvedInternalIds.TryGetValue(location.InternalId, out var path)
                    ? Path.GetRelativePath(installation.GameRoot, path)
                    : null;
                return new { locationInfo.Offset, locationInfo.PrimaryKey, locationInfo.InternalId, locationInfo.ProviderId,
                    locationInfo.ResourceType, locationInfo.DependencyOffsets,
                    Dependencies = locationInfo.DependencyOffsets.Select(dependencyOffset => RequireLocation(catalog, dependencyOffset).InternalId).ToArray(),
                    ResolvedBundlePath = bundleInternalId };
            }).ToArray())
        });
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            Key = keyText,
            Results = results,
            UnresolvedBundleInternalIds = selection.UnresolvedInternalIds,
            selection.UnlistedPhysicalBundleCount,
            Note = "Dependency closure is limited to location offsets parsed from this catalog. Provider extra data and runtime internal-ID transformations are not evaluated."
        }, JsonOptions));
        return 0;
    }

    private static D4CatalogLocation RequireLocation(D4BinaryCatalogV2 catalog, uint offset)
    {
        if (!catalog.Locations.TryGetValue(offset, out var location))
            throw new InvalidDataException($"Catalog location offset {offset} was not found.");
        return location;
    }

    private static object FormatLocation(D4CatalogLocation location, D4BinaryCatalogV2 catalog) => new
    {
        location.Offset,
        location.PrimaryKey,
        location.InternalId,
        location.ProviderId,
        location.ResourceType,
        location.DependencyOffsets,
        Dependencies = location.DependencyOffsets.Select(offset => RequireLocation(catalog, offset).InternalId).ToArray()
    };

    private static int ExtractMesh(D4InstallationInfo installation, IReadOnlyDictionary<string, string> options)
    {
        if (!options.TryGetValue("output", out var outputPath))
            throw new ArgumentException("Required option --output was not provided.");

        using var scanner = new D4UnityAssetScanner(message => Console.Error.WriteLine($"warning: {message}"));
        D4MeshAsset candidate;
        if (options.TryGetValue("mesh-id", out var meshIdText))
        {
            if (!D4AssetId.TryParse(meshIdText, out var meshId) || meshId == null)
                throw new ArgumentException("The --mesh-id value is malformed. Use a stable ID from list-meshes.");
            candidate = scanner.FindMesh(installation.GameRoot, meshId);
        }
        else if (options.TryGetValue("name", out var name))
        {
            var matches = scanner.FindMeshes(installation.GameRoot, name).ToArray();
            if (matches.Length == 0)
                throw new KeyNotFoundException($"No mesh matched --name '{name}'.");
            if (matches.Length > 1)
            {
                Console.Error.WriteLine($"Ambiguous mesh name '{name}' matched {matches.Length} meshes:");
                foreach (var match in matches)
                    Console.Error.WriteLine($"{match.Id.StableId}\t{match.Name}\t{Path.GetRelativePath(installation.GameRoot, match.BundlePath)}");
                throw new ArgumentException("Mesh name is ambiguous. Re-run with --mesh-id.");
            }
            candidate = matches[0];
        }
        else
        {
            throw new ArgumentException("Required option --mesh-id or --name was not provided.");
        }

        var geometryOnly = options.TryGetValue("geometry-only", out var geometryOnlyText)
            && bool.TryParse(geometryOnlyText, out var geometryOnlyEnabled)
            && geometryOnlyEnabled;
        var mesh = scanner.ReadMesh(installation.GameRoot, candidate.Id, allowGeometryOnly: geometryOnly);
        var bytes = D4Rmv2Converter.ConvertStaticMesh(mesh);
        var fullOutputPath = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullOutputPath)!);
        File.WriteAllBytes(fullOutputPath, bytes);
        Console.WriteLine($"Wrote {fullOutputPath} ({bytes.Length} bytes) from '{candidate.Name}', {mesh.Positions.Count} vertices, {mesh.SubMeshes.Count} triangle submesh(es).");
        return 0;
    }

    private static int Hierarchy(D4InstallationInfo installation, IReadOnlyDictionary<string, string> options)
    {
        D4AssetId meshId;
        using var scanner = new D4UnityAssetScanner(message => Console.Error.WriteLine($"warning: {message}"));
        if (options.TryGetValue("mesh-id", out var meshIdText))
        {
            if (!D4AssetId.TryParse(meshIdText, out var parsed) || parsed == null)
                throw new ArgumentException("The --mesh-id value is malformed. Use a stable ID from list-meshes.");
            meshId = parsed;
        }
        else if (options.TryGetValue("name", out var name))
        {
            var matches = scanner.FindMeshes(installation.GameRoot, name).ToArray();
            if (matches.Length != 1)
                throw new ArgumentException(matches.Length == 0
                    ? $"No mesh matched '{name}'."
                    : $"Mesh name '{name}' is ambiguous ({matches.Length} matches). Re-run with --mesh-id.");
            meshId = matches[0].Id;
        }
        else
        {
            throw new ArgumentException("Required option --mesh-id or --name was not provided.");
        }

        using var hierarchyScanner = new D4VisualHierarchyScanner();
        var hierarchy = hierarchyScanner.FindHierarchyAcrossBundles(installation.GameRoot, meshId);
        Console.WriteLine(JsonSerializer.Serialize(hierarchy, JsonOptions));
        return 0;
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Length; index++)
        {
            var key = args[index];
            if (!key.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected argument: {key}");
            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Option {key} requires a value.");
            result[key[2..]] = args[++index];
        }
        return result;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("DawnOfWar4.Extractor.Cli <inspect|inspect-bundle|list-catalog|resolve-catalog|list-meshes|extract-mesh> [options]");
        Console.WriteLine("  inspect       Validate installation and inventory catalogues, bundles and entity sidecars.");
        Console.WriteLine("  inspect-bundle --bundle <bundle-path> Inspect one UnityFS bundle and its SerializedFiles.");
        Console.WriteLine("  list-catalog  --game-root <path> [--key <string>] Summarize catalog keys, locations, and physical bundle coverage.");
        Console.WriteLine("  resolve-catalog --game-root <path> --key <string> Print matching locations and transitive dependency closure.");
        Console.WriteLine("  list-meshes   --game-root <path> [--name <query>] Scan catalog-selected bundles; --all-bundles true scans every physical bundle.");
        Console.WriteLine("  extract-mesh  --game-root <path> (--mesh-id <stable-id> | --name <text>) --output <file> [--geometry-only true] Convert one static triangle Mesh to RMV2; geometry-only explicitly discards skinned bind/rest-pose data.");
        Console.WriteLine("  hierarchy     --game-root <path> (--mesh-id <stable-id> | --name <text>) Report renderer, GameObject and ancestor usage relationships.");
    }
}
