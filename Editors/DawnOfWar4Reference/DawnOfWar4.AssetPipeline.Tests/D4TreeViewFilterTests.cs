using DawnOfWar4.AssetPipeline;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4TreeViewFilterTests
{
    [Fact]
    public void MissingFile_UsesSafeDefaults()
    {
        var filter = D4TreeViewFilter.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "TreeViewFilter.txt"));

        Assert.True(filter.IsVisible("Mesh"));
        Assert.True(filter.IsVisible("Texture2D"));
        Assert.False(filter.IsVisible("GameObject"));
    }

    [Fact]
    public void LoadsTypesIgnoringCommentsAndWhitespace()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "TreeViewFilter.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "# comment\n Mesh # inline\n\nTexture2D ");
        try
        {
            var filter = D4TreeViewFilter.Load(path);
            Assert.True(filter.IsVisible("mesh"));
            Assert.True(filter.IsVisible("Texture2D"));
            Assert.False(filter.IsVisible("GameObject"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void EmptyFile_FallsBackToSafeDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "TreeViewFilter.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "# only comment");
        try
        {
            var filter = D4TreeViewFilter.Load(path);
            Assert.True(filter.IsVisible("Mesh"));
            Assert.True(filter.IsVisible("Texture2D"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }
}
