namespace DawnOfWar4.AssetPipeline;

public sealed record D4AssetId(string CatalogueId, string BundleRelativePath, string SerializedFileName, long PathId, int ClassId)
{
    public string StableId => string.Join('/', Escape(CatalogueId), Escape(BundleRelativePath), Escape(SerializedFileName), PathId, ClassId);

    public static bool TryParse(string value, out D4AssetId? id)
    {
        id = null;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var parts = value.Split('/');
        if (parts.Length != 5 || !long.TryParse(parts[3], out var pathId) || !int.TryParse(parts[4], out var classId))
            return false;

        try
        {
            id = new D4AssetId(Unescape(parts[0]), Unescape(parts[1]), Unescape(parts[2]), pathId, classId);
            return true;
        }
        catch (UriFormatException)
        {
            return false;
        }
    }

    private static string Escape(string value) => Uri.EscapeDataString(value);
    private static string Unescape(string value) => Uri.UnescapeDataString(value);
}
