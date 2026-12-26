namespace GameWorld.Core.Rendering.Materials.Capabilities
{
    /// <summary>A capability of a material that can be drawn with alpha.</summary>
    public interface IAlphaCapability : ICapability
    {
        bool UseAlpha { get; set; }
    }
}
