using System.Text;

namespace DawnOfWar4.AssetPipeline;

public sealed record D4AddressablesCatalogInfo(string Path, string HashPath, long Size, string? CatalogHash, int Magic, int FormatVersion, int ThirdHeaderWord);

public static class D4AddressablesCatalog
{
    private const int ExpectedMagic = 0x0de38942;

    public static D4AddressablesCatalogInfo Inspect(string gameRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameRoot);
        var root = Path.GetFullPath(gameRoot);
        var catalogPath = Path.Combine(root, "Addressables", "Base", "catalog_base.bin");
        if (!File.Exists(catalogPath))
            throw new FileNotFoundException("Base Addressables catalog was not found.", catalogPath);

        var bytes = File.ReadAllBytes(catalogPath);
        if (bytes.Length < 12)
            throw new InvalidDataException("Base Addressables catalog is shorter than its minimum header.");

        var magic = BitConverter.ToInt32(bytes, 0);
        if (magic != ExpectedMagic)
            throw new InvalidDataException($"Unexpected catalog magic 0x{magic:X8}; expected 0x{ExpectedMagic:X8}.");
        var version = BitConverter.ToInt32(bytes, sizeof(int));
        var thirdHeaderWord = BitConverter.ToInt32(bytes, sizeof(int) * 2);
        if (version <= 0)
            throw new InvalidDataException($"Invalid catalog format version: {version}.");

        var hashPath = Path.Combine(Path.GetDirectoryName(catalogPath)!, "catalog_base.hash");
        var hash = File.Exists(hashPath) ? Encoding.ASCII.GetString(File.ReadAllBytes(hashPath)).Trim() : null;
        return new D4AddressablesCatalogInfo(catalogPath, hashPath, bytes.LongLength, hash, magic, version, thirdHeaderWord);
    }
}
