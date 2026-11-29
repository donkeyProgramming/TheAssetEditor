using System.Reflection;
using Microsoft.Xna.Framework;
using Shared.GameFormats.AnimationMeta.Definitions;
using Shared.GameFormats.AnimationMeta.Parsing;

namespace Editors.AnimationMeta.SuperView.Editing;

public enum SpatialMetaDataKind
{
    Effect,
    Prop,
    Blood,
    CameraShake,
    CrewLocation,
    SoundTrigger,
    SoundBuilding,
    Transform
}

// A tag's position, and its orientation and bone where it has them, read and written on the tag itself.
public sealed class SpatialMetaDataBinding(
    ParsedMetadataAttribute source,
    SpatialMetaDataKind kind,
    Func<Vector3> getPosition,
    Action<Vector3> setPosition,
    Func<Quaternion>? getOrientation = null,
    Action<Quaternion>? setOrientation = null,
    Func<int?>? getBoneIndex = null,
    bool attachToBone = false)
{
    public ParsedMetadataAttribute Source { get; } = source;
    public SpatialMetaDataKind Kind { get; } = kind;
    public bool AttachToBone { get; } = attachToBone;

    // Drawn as a plain marker; effects and props draw their own
    public bool UsesGenericMarker => Kind is not (SpatialMetaDataKind.Effect or SpatialMetaDataKind.Prop);
    public bool CanRotate => getOrientation != null && setOrientation != null;
    public int? BoneIndex => getBoneIndex?.Invoke();

    public Vector3 Position
    {
        get => getPosition();
        set => setPosition(value);
    }

    public Quaternion? Orientation
    {
        get => getOrientation?.Invoke();
        set
        {
            if (value.HasValue)
                setOrientation?.Invoke(value.Value);
        }
    }

    // The tag's position and orientation, in the frame its values are stored in
    public Matrix LocalTransform => Matrix.CreateFromQuaternion(Orientation ?? Quaternion.Identity) * Matrix.CreateTranslation(Position);
}

public static class SpatialMetaDataCatalog
{
    public static bool TryCreate(ParsedMetadataAttribute source, out SpatialMetaDataBinding binding)
    {
        if (source is IEffectMeta effect)
        {
            binding = new SpatialMetaDataBinding(source, SpatialMetaDataKind.Effect,
                () => effect.Position, value => effect.Position = value,
                () => new Quaternion(effect.Orientation), value => effect.Orientation = value.ToVector4(),
                () => effect.NodeIndex, effect.Tracking);
            return true;
        }

        if (source is Prop_v2 or Prop_v10 or Prop_v14 or Prop_v15 or Prop_v12_3K or AnimatedProp_v0 or AnimatedProp_v2)
            return TryCreateReflected(source, SpatialMetaDataKind.Prop, "Orientation", "BoneId", true, out binding);
        if (source is Blood_v5 or Blood_v11)
            return TryCreateReflected(source, SpatialMetaDataKind.Blood, "Orientation", "NodeIndex", source is Blood_v5 || ReadBoolean(source, "Tracking"), out binding);
        if (source is CameraShakePos)
            return TryCreateReflected(source, SpatialMetaDataKind.CameraShake, null, null, false, out binding);
        if (source is CrewLocation_v2 or CrewLocation_v10)
            return TryCreateReflected(source, SpatialMetaDataKind.CrewLocation, "Orientation", null, false, out binding);
        if (source is SoundTrigger_v4 or SoundTrigger_v10)
            return TryCreateReflected(source, SpatialMetaDataKind.SoundTrigger, null, "BoneIndex", true, out binding);
        if (source is SoundBuilding_v2)
            return TryCreateReflected(source, SpatialMetaDataKind.SoundBuilding, null, null, false, out binding);
        if (source is Transform_v10)
            return TryCreateReflected(source, SpatialMetaDataKind.Transform, "Orientation", "TargetNode", true, out binding);

        binding = null!;
        return false;
    }

    // Bound through the tag's own properties by name, so one rule covers every version of a tag
    private static bool TryCreateReflected(ParsedMetadataAttribute source, SpatialMetaDataKind kind, string? orientationName, string? boneIndexName,
        bool attachToBone, out SpatialMetaDataBinding binding)
    {
        var position = FindTaggedProperty(source, "Position");
        if (position?.PropertyType != typeof(Vector3))
        {
            binding = null!;
            return false;
        }

        var orientation = orientationName == null ? null : FindTaggedProperty(source, orientationName);
        var boneIndex = boneIndexName == null ? null : FindTaggedProperty(source, boneIndexName);
        var canRotate = orientation?.PropertyType == typeof(Vector4);
        binding = new SpatialMetaDataBinding(source, kind,
            () => (Vector3)position.GetValue(source)!, value => position.SetValue(source, value),
            canRotate ? () => new Quaternion((Vector4)orientation!.GetValue(source)!) : null,
            canRotate ? value => orientation!.SetValue(source, value.ToVector4()) : null,
            boneIndex?.PropertyType == typeof(int) ? () => (int)boneIndex.GetValue(source)! : null,
            attachToBone);
        return true;
    }

    // The most derived [MetaDataTag] property of that name
    private static PropertyInfo? FindTaggedProperty(ParsedMetadataAttribute source, string propertyName) =>
        source.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name == propertyName && property.CanRead && property.CanWrite &&
                property.GetCustomAttribute<MetaDataTagAttribute>(false) != null)
            .OrderByDescending(property => GetInheritanceDepth(property.DeclaringType))
            .FirstOrDefault();

    private static bool ReadBoolean(ParsedMetadataAttribute source, string propertyName) =>
        FindTaggedProperty(source, propertyName) is { } property && property.PropertyType == typeof(bool) && (bool)property.GetValue(source)!;

    private static int GetInheritanceDepth(Type? type)
    {
        var depth = 0;
        for (; type != null; type = type.BaseType)
            depth++;
        return depth;
    }
}
