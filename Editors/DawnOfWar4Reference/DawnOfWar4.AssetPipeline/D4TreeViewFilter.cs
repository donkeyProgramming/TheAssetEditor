namespace DawnOfWar4.AssetPipeline;

public sealed class D4TreeViewFilter
{
    private static readonly string[] Defaults = ["Mesh", "Texture2D"];

    private D4TreeViewFilter(IReadOnlySet<string> visibleTypes) => VisibleTypes = visibleTypes;

    public IReadOnlySet<string> VisibleTypes { get; }

    public bool IsVisible(string typeName) => VisibleTypes.Contains(typeName);

    public static D4TreeViewFilter Load(string path, Action<string>? warning = null)
    {
        if (!File.Exists(path))
            return new D4TreeViewFilter(Defaults.ToHashSet(StringComparer.OrdinalIgnoreCase));

        HashSet<string> types;
        try
        {
            types = File.ReadLines(path)
                .Select(x => x.Split('#', 2)[0].Trim())
                .Where(x => x.Length > 0)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warning?.Invoke($"Cannot read TreeViewFilter.txt: {e.Message}. Using safe defaults.");
            return new D4TreeViewFilter(Defaults.ToHashSet(StringComparer.OrdinalIgnoreCase));
        }
        foreach (var unknown in types.Where(x => !Defaults.Contains(x, StringComparer.OrdinalIgnoreCase)).ToArray())
        {
            warning?.Invoke($"Unknown TreeViewFilter type '{unknown}'; ignored.");
            types.Remove(unknown);
        }
        if (types.Count == 0)
        {
            warning?.Invoke("TreeViewFilter.txt is empty; using the safe default types Mesh and Texture2D.");
            types = Defaults.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        return new D4TreeViewFilter(types);
    }

    public static void CreateDefaultFile(string path)
    {
        if (File.Exists(path))
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, "# Unity serialized object types visible in the Dawn of War IV reference tree.\n# One Unity type name per line. Blank lines and comments are ignored.\n\nMesh\nTexture2D\n");
    }
}
