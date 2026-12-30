using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace DawnOfWar4.AssetPipeline;

public sealed record D4BundleInfo(string Path, long Size, uint UnityFsVersion, string EngineVersion);

public sealed record D4InstallationInfo(
    string GameRoot,
    string BuildVersion,
    string? BuildLabel,
    string BaseCataloguePath,
    long BaseCatalogueSize,
    string BaseCatalogueSha256,
    IReadOnlyList<D4BundleInfo> Bundles,
    IReadOnlyList<string> BiomeCatalogues,
    IReadOnlyList<D4EntitySidecarInfo> EntitySidecars);

public sealed record D4EntitySidecarInfo(string Path, long Size, string? Signature, string? Version);

public static class InstallationInspector
{
    private const int HeaderProbeLength = 128;

    public static D4InstallationInfo Inspect(string gameRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameRoot);
        var root = Path.GetFullPath(gameRoot);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Game installation directory not found: {root}");

        var catalogue = Path.Combine(root, "Addressables", "Base", "catalog_base.bin");
        if (!File.Exists(catalogue))
            throw new FileNotFoundException("Could not find Addressables\\Base\\catalog_base.bin.", catalogue);

        var versionPath = Path.Combine(root, "version.txt");
        var versionLines = File.Exists(versionPath) ? File.ReadAllLines(versionPath) : [];
        var catalogueHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(catalogue))).ToLowerInvariant();
        var bundles = Directory.EnumerateFiles(Path.Combine(root, "Addressables"), "*.bundle", SearchOption.AllDirectories)
            .Select(ReadBundleHeader)
            .OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var biomeCatalogues = Directory.EnumerateFiles(Path.Combine(root, "Addressables"), "catalog_*.bin", SearchOption.AllDirectories)
            .Where(x => !string.Equals(x, catalogue, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var entitySidecars = EnumerateEntitySidecars(root);

        return new D4InstallationInfo(root,
            versionLines.FirstOrDefault()?.Trim() ?? "unknown",
            versionLines.Skip(1).FirstOrDefault()?.Trim(),
            catalogue,
            new FileInfo(catalogue).Length,
            catalogueHash,
            bundles,
            biomeCatalogues,
            entitySidecars);
    }

    private static D4BundleInfo ReadBundleHeader(string path)
    {
        using var stream = File.OpenRead(path);
        var probe = new byte[Math.Min(HeaderProbeLength, (int)Math.Min(stream.Length, HeaderProbeLength))];
        stream.ReadExactly(probe);
        var nul = Array.IndexOf(probe, (byte)0);
        var signature = nul < 0 ? Encoding.ASCII.GetString(probe) : Encoding.ASCII.GetString(probe, 0, nul);
        if (!string.Equals(signature, "UnityFS", StringComparison.Ordinal))
            return new D4BundleInfo(path, stream.Length, 0, $"Unsupported signature: {signature}");

        var position = nul + 1;
        if (probe.Length < position + sizeof(uint))
            return new D4BundleInfo(path, stream.Length, 0, "Truncated UnityFS header");

        var formatVersion = BinaryPrimitives.ReadUInt32BigEndian(probe.AsSpan(position, sizeof(uint)));
        position += sizeof(uint);
        var playerVersion = ReadNullTerminated(probe, ref position);
        var engineVersion = ReadNullTerminated(probe, ref position);
        return new D4BundleInfo(path, stream.Length, formatVersion,
            string.IsNullOrWhiteSpace(engineVersion) ? playerVersion : engineVersion);
    }

    private static string ReadNullTerminated(byte[] data, ref int position)
    {
        if (position >= data.Length)
            return string.Empty;
        var end = Array.IndexOf(data, (byte)0, position);
        if (end < 0)
        {
            position = data.Length;
            return string.Empty;
        }
        var value = Encoding.UTF8.GetString(data, position, end - position);
        position = end + 1;
        return value;
    }

    private static IReadOnlyList<D4EntitySidecarInfo> EnumerateEntitySidecars(string root)
    {
        var results = new List<D4EntitySidecarInfo>();
        foreach (var path in Directory.EnumerateFiles(root, "*.entities", SearchOption.AllDirectories))
        {
            using var stream = File.OpenRead(path);
            var bytes = new byte[Math.Min(64, (int)Math.Min(64, stream.Length))];
            stream.ReadExactly(bytes);
            var signature = bytes.Length >= 8 ? Encoding.ASCII.GetString(bytes, 0, 8).TrimEnd('\0') : null;
            var version = bytes.Length >= 12 ? BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8, 4)).ToString() : null;
            results.Add(new D4EntitySidecarInfo(path, stream.Length, signature, version));
        }
        return results;
    }
}
