using DawnOfWar4.AssetPipeline;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4AssetIdTests
{
    [Fact]
    public void StableId_RoundTripsSegmentsThatContainSlashes()
    {
        var expected = new D4AssetId("base/catalogue", "Addressables/Base/mesh.bundle", "CAB/file", 123456789, 43);

        Assert.True(D4AssetId.TryParse(expected.StableId, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("")]
    [InlineData("base/bundle/file/not-a-path-id/43")]
    [InlineData("base/bundle/file/123/unknown-class")]
    public void TryParse_RejectsMalformedIds(string value)
    {
        Assert.False(D4AssetId.TryParse(value, out _));
    }
}
