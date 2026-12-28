using System.Reflection;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using Shared.GameFormats.RigidModel.Types;

namespace Editors.KitbasherEditor.UvEditor.Textures
{
    /// <summary>A texture the mesh material points at.</summary>
    public sealed record UvTextureSlot(TextureType Type, string Path)
    {
        public string DisplayName => $"{Type}: {System.IO.Path.GetFileName(Path)}";
    }

    /// <summary>An entry of the texture drop down. <see cref="Slot"/> is null for the entry that shows no texture.</summary>
    public sealed record UvTextureOption(string DisplayName, UvTextureSlot? Slot)
    {
        public override string ToString() => DisplayName;
    }

    public static class UvMeshTextures
    {
        /// <summary>The textures that the capabilities use, in the order the capabilities declare them. A texture that is switched off or has no path is left out, and so is a repeat of the same slot and path.</summary>
        public static IReadOnlyList<UvTextureSlot> From(IEnumerable<ICapability>? capabilities)
        {
            var result = new List<UvTextureSlot>();
            if (capabilities == null)
                return result;

            foreach (var capability in capabilities)
            {
                foreach (var property in capability.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (property.PropertyType != typeof(TextureInput) || property.GetIndexParameters().Length != 0)
                        continue;
                    if (property.GetValue(capability) is not TextureInput { UseTexture: true } input || string.IsNullOrWhiteSpace(input.TexturePath))
                        continue;

                    var slot = new UvTextureSlot(input.Type, input.TexturePath);
                    if (!result.Contains(slot))
                        result.Add(slot);
                }
            }

            return result;
        }
    }
}
