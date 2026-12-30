using System.Text.Json;
using DawnOfWar4.AssetPipeline;
using Shared.Core.PackFiles.Models;
using Shared.Ui.BaseDialogs.PackFileTree;

namespace Editors.DawnOfWar4Reference;

internal sealed class D4ReferenceTooltipProvider : IPackFileTooltipProvider
{
    public bool CanDescribe(string fullPath) => fullPath.EndsWith(".d4mesh", StringComparison.OrdinalIgnoreCase) || fullPath.EndsWith(".d4texture", StringComparison.OrdinalIgnoreCase);

    public object? GetTooltip(PackFile file, string fullPath)
    {
        var descriptor = JsonSerializer.Deserialize<D4ReferenceAssetDescriptor>(file.DataSource.ReadData());
        if (descriptor == null)
            return null;
        var dimensions = descriptor.Width.HasValue && descriptor.Height.HasValue
            ? $"\nDimensions: {descriptor.Width} × {descriptor.Height}\nTexture format: {descriptor.TextureFormat?.ToString() ?? "unknown"}"
            : string.Empty;
        if (descriptor.TypeName == "Texture2D")
            dimensions += $"\nMip count: {descriptor.MipCount?.ToString() ?? "unknown"}";
        return $"{descriptor.TypeName}: {descriptor.Name}{dimensions}\nStable ID: {descriptor.Id.StableId}\nSource: {descriptor.Id.BundleRelativePath}\nObject ID: {descriptor.Id.PathId}";
    }
}
