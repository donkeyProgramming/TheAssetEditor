using System.Collections.ObjectModel;
using Editors.BmdEditor.Exporting;
using Editors.BmdEditor.Services;
using Microsoft.Xna.Framework;
using Shared.Core.Misc;
using Shared.GameFormats.Bmd;
using Shared.GameFormats.RigidModel.Transforms;
using Shared.Ui.Common;

namespace Editors.BmdEditor.Elements
{
    // One class per kind of element in a BMD file, as the component tree, the details panel and the 3D view show it

    public abstract class BmdElementViewModel(string elementType, string displayName, string description = "") : NotifyPropertyChangedImpl
    {
        public string ElementType { get; } = elementType;
        public string DisplayName { get; } = displayName;
        public string Description { get; } = description;
        public virtual ObservableCollection<BmdElementViewModel> Children { get; } = [];

        /// <summary>Raised whenever a transform (or other editable) property changes the
        /// underlying domain data - the editor subscribes to mark the file dirty and refresh the
        /// 3D view's visual for this element.</summary>
        public event Action? Modified;
        protected void RaiseModified() => Modified?.Invoke();

        // Gizmo support: every editable category can be translated; rotation and scale are only
        // exposed where the format carries them (see the per-category overrides).
        public virtual bool SupportsRotate => false;
        public virtual bool SupportsScale => false;
        public virtual Vector3 GizmoPosition { get => Vector3.Zero; set { } }
        public virtual Quaternion GizmoOrientation => Quaternion.Identity;
        public virtual void ApplyTranslateDelta(Vector3 worldDelta) { }
        public virtual void ApplyRotateDelta(Vector3 deltaEulerDegrees) { }
        public virtual void ApplyScaleFactor(float factor) { }
    }

    public class BattlefieldBuildingViewModel(BattlefieldBuilding building) : BmdElementViewModel("Battlefield Building", building.BuildingKey, $"Version: {building.Version}")
    {
        public BattlefieldBuilding Building { get; } = building;
    }

    public class PropInfoViewModel(PropInfo prop, string propFilePath) : BmdElementViewModel(prop.IsDecal ? "Decal" : "Prop", System.IO.Path.GetFileNameWithoutExtension(propFilePath) ?? "Unknown Prop", $"Version: {prop.PropInfoVersion}")
    {
        public PropInfo Prop { get; } = prop;
        public string PropName { get; } = System.IO.Path.GetFileNameWithoutExtension(propFilePath) ?? "Unknown Prop";
        public string PropFilePath { get; } = propFilePath;

        // Full position/rotation/scale - props (including decals) store a real transform matrix.
        public float PositionX { get => Prop.Transform.Translation.X; set => SetPosition(value, PositionY, PositionZ); }
        public float PositionY { get => Prop.Transform.Translation.Y; set => SetPosition(PositionX, value, PositionZ); }
        public float PositionZ { get => Prop.Transform.Translation.Z; set => SetPosition(PositionX, PositionY, value); }

        public float RotationXDegrees { get => TerryTransform.Decompose(Prop.Transform).EulerDegrees.X; set => SetRotation(value, RotationYDegrees, RotationZDegrees); }
        public float RotationYDegrees { get => TerryTransform.Decompose(Prop.Transform).EulerDegrees.Y; set => SetRotation(RotationXDegrees, value, RotationZDegrees); }
        public float RotationZDegrees { get => TerryTransform.Decompose(Prop.Transform).EulerDegrees.Z; set => SetRotation(RotationXDegrees, RotationYDegrees, value); }

        public float ScaleX { get => TerryTransform.Decompose(Prop.Transform).Scale.X; set => SetScale(value, ScaleY, ScaleZ); }
        public float ScaleY { get => TerryTransform.Decompose(Prop.Transform).Scale.Y; set => SetScale(ScaleX, value, ScaleZ); }
        public float ScaleZ { get => TerryTransform.Decompose(Prop.Transform).Scale.Z; set => SetScale(ScaleX, ScaleY, value); }

        void SetPosition(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Prop.Transform);
            Prop.Transform = TerryTransform.Compose(new Vector3(x, y, z), d.EulerDegrees, d.Scale);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void SetRotation(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Prop.Transform);
            Prop.Transform = TerryTransform.Compose(d.Position, new Vector3(x, y, z), d.Scale);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void SetScale(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Prop.Transform);
            Prop.Transform = TerryTransform.Compose(d.Position, d.EulerDegrees, new Vector3(x, y, z));
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        public override bool SupportsRotate => true;
        public override bool SupportsScale => true;
        public override Vector3 GizmoPosition { get => new(PositionX, PositionY, PositionZ); set => SetPosition(value.X, value.Y, value.Z); }
        public override Quaternion GizmoOrientation => TerryTransform.EulerDegreesToQuaternion(new Vector3(RotationXDegrees, RotationYDegrees, RotationZDegrees));
        public override void ApplyTranslateDelta(Vector3 worldDelta) => SetPosition(PositionX + worldDelta.X, PositionY + worldDelta.Y, PositionZ + worldDelta.Z);
        public override void ApplyRotateDelta(Vector3 deltaEulerDegrees) => SetRotation(RotationXDegrees + deltaEulerDegrees.X, RotationYDegrees + deltaEulerDegrees.Y, RotationZDegrees + deltaEulerDegrees.Z);
        public override void ApplyScaleFactor(float factor) => SetScale(ScaleX * factor, ScaleY * factor, ScaleZ * factor);
    }

    public class VfxInfoViewModel(VfxInfo vfx) : BmdElementViewModel("VFX", vfx.VfxString, $"Version: {vfx.VfxInfoVersion}")
    {
        public VfxInfo Vfx { get; } = vfx;

        // Full position/rotation/scale - VFX carries a real transform matrix.
        public float PositionX { get => Vfx.Transform.Translation.X; set => SetPosition(value, PositionY, PositionZ); }
        public float PositionY { get => Vfx.Transform.Translation.Y; set => SetPosition(PositionX, value, PositionZ); }
        public float PositionZ { get => Vfx.Transform.Translation.Z; set => SetPosition(PositionX, PositionY, value); }

        public float RotationXDegrees { get => TerryTransform.Decompose(Vfx.Transform).EulerDegrees.X; set => SetRotation(value, RotationYDegrees, RotationZDegrees); }
        public float RotationYDegrees { get => TerryTransform.Decompose(Vfx.Transform).EulerDegrees.Y; set => SetRotation(RotationXDegrees, value, RotationZDegrees); }
        public float RotationZDegrees { get => TerryTransform.Decompose(Vfx.Transform).EulerDegrees.Z; set => SetRotation(RotationXDegrees, RotationYDegrees, value); }

        public float ScaleX { get => TerryTransform.Decompose(Vfx.Transform).Scale.X; set => SetScale(value, ScaleY, ScaleZ); }
        public float ScaleY { get => TerryTransform.Decompose(Vfx.Transform).Scale.Y; set => SetScale(ScaleX, value, ScaleZ); }
        public float ScaleZ { get => TerryTransform.Decompose(Vfx.Transform).Scale.Z; set => SetScale(ScaleX, ScaleY, value); }

        void SetPosition(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Vfx.Transform);
            Vfx.Transform = TerryTransform.Compose(new Vector3(x, y, z), d.EulerDegrees, d.Scale);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void SetRotation(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Vfx.Transform);
            Vfx.Transform = TerryTransform.Compose(d.Position, new Vector3(x, y, z), d.Scale);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void SetScale(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Vfx.Transform);
            Vfx.Transform = TerryTransform.Compose(d.Position, d.EulerDegrees, new Vector3(x, y, z));
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        public override bool SupportsRotate => true;
        public override bool SupportsScale => true;
        public override Vector3 GizmoPosition { get => new(PositionX, PositionY, PositionZ); set => SetPosition(value.X, value.Y, value.Z); }
        public override Quaternion GizmoOrientation => TerryTransform.EulerDegreesToQuaternion(new Vector3(RotationXDegrees, RotationYDegrees, RotationZDegrees));
        public override void ApplyTranslateDelta(Vector3 worldDelta) => SetPosition(PositionX + worldDelta.X, PositionY + worldDelta.Y, PositionZ + worldDelta.Z);
        public override void ApplyRotateDelta(Vector3 deltaEulerDegrees) => SetRotation(RotationXDegrees + deltaEulerDegrees.X, RotationYDegrees + deltaEulerDegrees.Y, RotationZDegrees + deltaEulerDegrees.Z);
        public override void ApplyScaleFactor(float factor) => SetScale(ScaleX * factor, ScaleY * factor, ScaleZ * factor);
    }

    public class PointLightInfoViewModel(PointLightInfo light) : BmdElementViewModel("Point Light", $"Point Light at ({light.Position.X:F1}, {light.Position.Y:F1}, {light.Position.Z:F1})",
          $"Radius: {light.Radius:F1}, Color: ({light.Red:F1}, {light.Green:F1}, {light.Blue:F1})")
    {
        public PointLightInfo Light { get; } = light;

        // Position only - a point light is omnidirectional, no rotation/scale in the format.
        public float PositionX { get => Light.Position.X; set { Light.Position = new RmvVector3(value, Light.Position.Y, Light.Position.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float PositionY { get => Light.Position.Y; set { Light.Position = new RmvVector3(Light.Position.X, value, Light.Position.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float PositionZ { get => Light.Position.Z; set { Light.Position = new RmvVector3(Light.Position.X, Light.Position.Y, value); NotifyPropertyChanged(); RaiseModified(); } }

        public override Vector3 GizmoPosition { get => new(PositionX, PositionY, PositionZ); set { PositionX = value.X; PositionY = value.Y; PositionZ = value.Z; } }
        public override void ApplyTranslateDelta(Vector3 worldDelta) => GizmoPosition += worldDelta;

        /// <summary>Names match <c>BmdTerryProjectWriter.BuildPointLightEntity</c>'s mapping.</summary>
        public string[] AnimationTypeNames { get; } = ["LAT_NONE", "LAT_RADIUS_SIN", "LAT_RADIUS_SIN_SIN"];

        public string AnimationTypeName
        {
            get => Light.AnimationTypeEnum switch { 1 => "LAT_RADIUS_SIN", 2 => "LAT_RADIUS_SIN_SIN", _ => "LAT_NONE" };
            set
            {
                Light.AnimationTypeEnum = value switch { "LAT_RADIUS_SIN" => 1, "LAT_RADIUS_SIN_SIN" => 2, _ => (byte)0 };
                NotifyPropertyChanged();
                RaiseModified();
            }
        }
    }

    public class SpotLightInfoViewModel(SpotLightInfo light) : BmdElementViewModel("Spot Light", $"Spot Light at ({light.Position.X:F1}, {light.Position.Y:F1}, {light.Position.Z:F1})",
          $"RGB: ({light.IntensityRed:F2},{light.IntensityGreen:F2},{light.IntensityBlue:F2}), Length: {light.Length:F2}")
    {
        public SpotLightInfo Light { get; } = light;

        // Position + rotation (from the stored quaternion) - no scale field in the format.
        public float PositionX { get => Light.Position.X; set { Light.Position = new RmvVector3(value, Light.Position.Y, Light.Position.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float PositionY { get => Light.Position.Y; set { Light.Position = new RmvVector3(Light.Position.X, value, Light.Position.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float PositionZ { get => Light.Position.Z; set { Light.Position = new RmvVector3(Light.Position.X, Light.Position.Y, value); NotifyPropertyChanged(); RaiseModified(); } }

        Vector3 EulerDegrees => TerryTransform.QuaternionToEulerDegrees(Light.QuartX, Light.QuartY, Light.QuartZ, Light.QuartW);

        public float RotationXDegrees { get => EulerDegrees.X; set => SetRotation(value, RotationYDegrees, RotationZDegrees); }
        public float RotationYDegrees { get => EulerDegrees.Y; set => SetRotation(RotationXDegrees, value, RotationZDegrees); }
        public float RotationZDegrees { get => EulerDegrees.Z; set => SetRotation(RotationXDegrees, RotationYDegrees, value); }

        void SetRotation(float x, float y, float z)
        {
            var q = TerryTransform.EulerDegreesToQuaternion(new Vector3(x, y, z));
            Light.QuartX = q.X;
            Light.QuartY = q.Y;
            Light.QuartZ = q.Z;
            Light.QuartW = q.W;
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        public override bool SupportsRotate => true;
        public override Vector3 GizmoPosition { get => new(PositionX, PositionY, PositionZ); set { PositionX = value.X; PositionY = value.Y; PositionZ = value.Z; } }
        public override Quaternion GizmoOrientation => new(Light.QuartX, Light.QuartY, Light.QuartZ, Light.QuartW);
        public override void ApplyTranslateDelta(Vector3 worldDelta) => GizmoPosition += worldDelta;
        public override void ApplyRotateDelta(Vector3 deltaEulerDegrees) => SetRotation(RotationXDegrees + deltaEulerDegrees.X, RotationYDegrees + deltaEulerDegrees.Y, RotationZDegrees + deltaEulerDegrees.Z);
    }

    public class SoundInfoViewModel(SoundInfo sound) : BmdElementViewModel("Sound", sound.SoundString, $"Type: {sound.TypeString}, Version: {sound.Version}")
    {
        public SoundInfo Sound { get; } = sound;

        // Position only, per-coordinate - sounds have no rotation/scale, and multi-point sounds
        // (SST_LINE_LIST/SST_MULTI_POINT) need each coordinate independently movable. CoordList[0]
        // also doubles as "the" position for single-point sounds (SST_SPHERE) and as the gizmo's
        // drag target (OffsetAll moves every point together, rigidly).
        public ObservableCollection<SoundPointViewModel> Points { get; } =
            new(System.Linq.Enumerable.Range(0, sound.CoordList.Length).Select(i => new SoundPointViewModel(sound, i)));

        public bool HasPoints => Sound.CoordList.Length > 0;

        public float PositionX { get => HasPoints ? Sound.CoordList[0].X : 0; set { if (HasPoints) { Sound.CoordList[0].X = value; NotifyPropertyChanged(); RaiseModified(); } } }
        public float PositionY { get => HasPoints ? Sound.CoordList[0].Y : 0; set { if (HasPoints) { Sound.CoordList[0].Y = value; NotifyPropertyChanged(); RaiseModified(); } } }
        public float PositionZ { get => HasPoints ? Sound.CoordList[0].Z : 0; set { if (HasPoints) { Sound.CoordList[0].Z = value; NotifyPropertyChanged(); RaiseModified(); } } }

        /// <summary>Rigidly offsets every coordinate by the same delta - used by the gizmo drag.</summary>
        public void OffsetAll(Vector3 delta)
        {
            for (var i = 0; i < Sound.CoordList.Length; i++)
            {
                Sound.CoordList[i].X += delta.X;
                Sound.CoordList[i].Y += delta.Y;
                Sound.CoordList[i].Z += delta.Z;
            }
            foreach (var p in Points)
                p.RefreshFromDomain();
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        public override Vector3 GizmoPosition { get => new(PositionX, PositionY, PositionZ); set => OffsetAll(value - GizmoPosition); }
        public override void ApplyTranslateDelta(Vector3 worldDelta) => OffsetAll(worldDelta);

        /// <summary>Known values seen across the corpus and referenced by the Terry exporter; the
        /// combo box is editable too since this field isn't a strictly closed enum.</summary>
        public string[] TypeNames { get; } = ["SST_POINT", "SST_SPHERE", "SST_LINE_LIST", "SST_MULTI_POINT", "SST_RIVER"];
    }

    /// <summary>One editable coordinate within a <see cref="SoundInfoViewModel"/>'s CoordList.</summary>
    public class SoundPointViewModel(SoundInfo sound, int index) : NotifyPropertyChangedImpl
    {
        public int Index => index;
        public float X { get => sound.CoordList[index].X; set { sound.CoordList[index].X = value; NotifyPropertyChanged(); } }
        public float Y { get => sound.CoordList[index].Y; set { sound.CoordList[index].Y = value; NotifyPropertyChanged(); } }
        public float Z { get => sound.CoordList[index].Z; set { sound.CoordList[index].Z = value; NotifyPropertyChanged(); } }
        public void RefreshFromDomain() => NotifyPropertyChanged(string.Empty);
    }

    public class PolyMeshInfoViewModel(PolyMeshInfo mesh) : BmdElementViewModel("PolyMesh", mesh.MaterialString, $"Vertices: {mesh.VertexList.Length}, Triangles: {mesh.TriangleList.Length / 3}")
    {
        public PolyMeshInfo Mesh { get; } = mesh;

        /// <summary>Version &gt; 3 carries a real transform matrix (full TRS); version &le; 3 has
        /// no separate transform at all - its vertices are already baked into world space, so
        /// "moving" it means bulk-offsetting every vertex (translate only, no rotate/scale).</summary>
        public bool HasTransform => Mesh.PolyMeshVersion > 3;

        public float PositionX
        {
            get => HasTransform ? Mesh.Transform.Translation.X : (Mesh.VertexList.Length > 0 ? Mesh.VertexList[0].X : 0);
            set { if (HasTransform) SetPosition(value, PositionY, PositionZ); else OffsetVertices(value - PositionX, 0, 0); }
        }
        public float PositionY
        {
            get => HasTransform ? Mesh.Transform.Translation.Y : (Mesh.VertexList.Length > 0 ? Mesh.VertexList[0].Y : 0);
            set { if (HasTransform) SetPosition(PositionX, value, PositionZ); else OffsetVertices(0, value - PositionY, 0); }
        }
        public float PositionZ
        {
            get => HasTransform ? Mesh.Transform.Translation.Z : (Mesh.VertexList.Length > 0 ? Mesh.VertexList[0].Z : 0);
            set { if (HasTransform) SetPosition(PositionX, PositionY, value); else OffsetVertices(0, 0, value - PositionZ); }
        }

        public float RotationXDegrees { get => HasTransform ? TerryTransform.Decompose(Mesh.Transform).EulerDegrees.X : 0; set { if (HasTransform) SetRotation(value, RotationYDegrees, RotationZDegrees); } }
        public float RotationYDegrees { get => HasTransform ? TerryTransform.Decompose(Mesh.Transform).EulerDegrees.Y : 0; set { if (HasTransform) SetRotation(RotationXDegrees, value, RotationZDegrees); } }
        public float RotationZDegrees { get => HasTransform ? TerryTransform.Decompose(Mesh.Transform).EulerDegrees.Z : 0; set { if (HasTransform) SetRotation(RotationXDegrees, RotationYDegrees, value); } }

        public float ScaleX { get => HasTransform ? TerryTransform.Decompose(Mesh.Transform).Scale.X : 1; set { if (HasTransform) SetScale(value, ScaleY, ScaleZ); } }
        public float ScaleY { get => HasTransform ? TerryTransform.Decompose(Mesh.Transform).Scale.Y : 1; set { if (HasTransform) SetScale(ScaleX, value, ScaleZ); } }
        public float ScaleZ { get => HasTransform ? TerryTransform.Decompose(Mesh.Transform).Scale.Z : 1; set { if (HasTransform) SetScale(ScaleX, ScaleY, value); } }

        void SetPosition(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Mesh.Transform);
            Mesh.Transform = TerryTransform.Compose(new Vector3(x, y, z), d.EulerDegrees, d.Scale);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void SetRotation(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Mesh.Transform);
            Mesh.Transform = TerryTransform.Compose(d.Position, new Vector3(x, y, z), d.Scale);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void SetScale(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Mesh.Transform);
            Mesh.Transform = TerryTransform.Compose(d.Position, d.EulerDegrees, new Vector3(x, y, z));
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void OffsetVertices(float dx, float dy, float dz)
        {
            for (var i = 0; i < Mesh.VertexList.Length; i++)
            {
                Mesh.VertexList[i].X += dx;
                Mesh.VertexList[i].Y += dy;
                Mesh.VertexList[i].Z += dz;
            }
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        public override bool SupportsRotate => HasTransform;
        public override bool SupportsScale => HasTransform;
        public override Vector3 GizmoPosition { get => new(PositionX, PositionY, PositionZ); set { PositionX = value.X; PositionY = value.Y; PositionZ = value.Z; } }
        public override Quaternion GizmoOrientation => HasTransform ? TerryTransform.EulerDegreesToQuaternion(new Vector3(RotationXDegrees, RotationYDegrees, RotationZDegrees)) : Quaternion.Identity;
        public override void ApplyTranslateDelta(Vector3 worldDelta) { if (HasTransform) SetPosition(PositionX + worldDelta.X, PositionY + worldDelta.Y, PositionZ + worldDelta.Z); else OffsetVertices(worldDelta.X, worldDelta.Y, worldDelta.Z); }
        public override void ApplyRotateDelta(Vector3 deltaEulerDegrees) { if (HasTransform) SetRotation(RotationXDegrees + deltaEulerDegrees.X, RotationYDegrees + deltaEulerDegrees.Y, RotationZDegrees + deltaEulerDegrees.Z); }
        public override void ApplyScaleFactor(float factor) { if (HasTransform) SetScale(ScaleX * factor, ScaleY * factor, ScaleZ * factor); }
    }

    public class LightProbeInfoViewModel(LightProbeInfo probe) : BmdElementViewModel("Light Probe", $"Probe_{probe.Position.X:F2}_{probe.Position.Y:F2}_{probe.Position.Z:F2}",
          $"Inner: {probe.InnerRadius:F2}, Outer: {probe.OuterRadius:F2}, Primary: {probe.Primary}")
    {
        public LightProbeInfo Probe { get; } = probe;

        // Position only - light probes have no rotation, and radius (not "scale") controls extent.
        public float PositionX { get => Probe.Position.X; set { Probe.Position = new RmvVector3(value, Probe.Position.Y, Probe.Position.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float PositionY { get => Probe.Position.Y; set { Probe.Position = new RmvVector3(Probe.Position.X, value, Probe.Position.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float PositionZ { get => Probe.Position.Z; set { Probe.Position = new RmvVector3(Probe.Position.X, Probe.Position.Y, value); NotifyPropertyChanged(); RaiseModified(); } }

        public override Vector3 GizmoPosition { get => new(PositionX, PositionY, PositionZ); set { PositionX = value.X; PositionY = value.Y; PositionZ = value.Z; } }
        public override void ApplyTranslateDelta(Vector3 worldDelta) => GizmoPosition += worldDelta;
    }

    public class TerrainHoleInfoViewModel(TerrainHoleTriangleInfo hole) : BmdElementViewModel("Terrain Hole", $"Hole at ({hole.FirstVert.X:F1}, {hole.FirstVert.Y:F1}, {hole.FirstVert.Z:F1})",
          $"Version: {hole.TerrainHoleVersion}")
    {
        public TerrainHoleTriangleInfo Hole { get; } = hole;

        // Three independently draggable vertices - a triangle has no single "transform", and no
        // rotation/scale concept applies to a set of raw points.
        public float FirstVertX { get => Hole.FirstVert.X; set { Hole.FirstVert = new RmvVector3(value, Hole.FirstVert.Y, Hole.FirstVert.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float FirstVertY { get => Hole.FirstVert.Y; set { Hole.FirstVert = new RmvVector3(Hole.FirstVert.X, value, Hole.FirstVert.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float FirstVertZ { get => Hole.FirstVert.Z; set { Hole.FirstVert = new RmvVector3(Hole.FirstVert.X, Hole.FirstVert.Y, value); NotifyPropertyChanged(); RaiseModified(); } }

        public float SecondVertX { get => Hole.SecondVert.X; set { Hole.SecondVert = new RmvVector3(value, Hole.SecondVert.Y, Hole.SecondVert.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float SecondVertY { get => Hole.SecondVert.Y; set { Hole.SecondVert = new RmvVector3(Hole.SecondVert.X, value, Hole.SecondVert.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float SecondVertZ { get => Hole.SecondVert.Z; set { Hole.SecondVert = new RmvVector3(Hole.SecondVert.X, Hole.SecondVert.Y, value); NotifyPropertyChanged(); RaiseModified(); } }

        public float ThirdVertX { get => Hole.ThirdVert.X; set { Hole.ThirdVert = new RmvVector3(value, Hole.ThirdVert.Y, Hole.ThirdVert.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float ThirdVertY { get => Hole.ThirdVert.Y; set { Hole.ThirdVert = new RmvVector3(Hole.ThirdVert.X, value, Hole.ThirdVert.Z); NotifyPropertyChanged(); RaiseModified(); } }
        public float ThirdVertZ { get => Hole.ThirdVert.Z; set { Hole.ThirdVert = new RmvVector3(Hole.ThirdVert.X, Hole.ThirdVert.Y, value); NotifyPropertyChanged(); RaiseModified(); } }

        /// <summary>Rigidly offsets all three vertices by the same delta - used by the gizmo drag.</summary>
        public void OffsetAll(Vector3 delta)
        {
            Hole.FirstVert = new RmvVector3(Hole.FirstVert.X + delta.X, Hole.FirstVert.Y + delta.Y, Hole.FirstVert.Z + delta.Z);
            Hole.SecondVert = new RmvVector3(Hole.SecondVert.X + delta.X, Hole.SecondVert.Y + delta.Y, Hole.SecondVert.Z + delta.Z);
            Hole.ThirdVert = new RmvVector3(Hole.ThirdVert.X + delta.X, Hole.ThirdVert.Y + delta.Y, Hole.ThirdVert.Z + delta.Z);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        public override Vector3 GizmoPosition { get => new(FirstVertX, FirstVertY, FirstVertZ); set => OffsetAll(value - GizmoPosition); }
        public override void ApplyTranslateDelta(Vector3 worldDelta) => OffsetAll(worldDelta);
    }

    public class CscInfoViewModel(CscInfo csc) : BmdElementViewModel("CSC Info", csc.SceneFile, $"Version: {csc.Version}")
    {
        public CscInfo Csc { get; } = csc;

        // Full position/rotation/scale - composite scene references carry a real transform matrix.
        public float PositionX { get => Csc.Transform.Translation.X; set => SetPosition(value, PositionY, PositionZ); }
        public float PositionY { get => Csc.Transform.Translation.Y; set => SetPosition(PositionX, value, PositionZ); }
        public float PositionZ { get => Csc.Transform.Translation.Z; set => SetPosition(PositionX, PositionY, value); }

        public float RotationXDegrees { get => TerryTransform.Decompose(Csc.Transform).EulerDegrees.X; set => SetRotation(value, RotationYDegrees, RotationZDegrees); }
        public float RotationYDegrees { get => TerryTransform.Decompose(Csc.Transform).EulerDegrees.Y; set => SetRotation(RotationXDegrees, value, RotationZDegrees); }
        public float RotationZDegrees { get => TerryTransform.Decompose(Csc.Transform).EulerDegrees.Z; set => SetRotation(RotationXDegrees, RotationYDegrees, value); }

        public float ScaleX { get => TerryTransform.Decompose(Csc.Transform).Scale.X; set => SetScale(value, ScaleY, ScaleZ); }
        public float ScaleY { get => TerryTransform.Decompose(Csc.Transform).Scale.Y; set => SetScale(ScaleX, value, ScaleZ); }
        public float ScaleZ { get => TerryTransform.Decompose(Csc.Transform).Scale.Z; set => SetScale(ScaleX, ScaleY, value); }

        void SetPosition(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Csc.Transform);
            Csc.Transform = TerryTransform.Compose(new Vector3(x, y, z), d.EulerDegrees, d.Scale);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void SetRotation(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Csc.Transform);
            Csc.Transform = TerryTransform.Compose(d.Position, new Vector3(x, y, z), d.Scale);
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        void SetScale(float x, float y, float z)
        {
            var d = TerryTransform.Decompose(Csc.Transform);
            Csc.Transform = TerryTransform.Compose(d.Position, d.EulerDegrees, new Vector3(x, y, z));
            NotifyPropertyChanged(string.Empty);
            RaiseModified();
        }

        public override bool SupportsRotate => true;
        public override bool SupportsScale => true;
        public override Vector3 GizmoPosition { get => new(PositionX, PositionY, PositionZ); set => SetPosition(value.X, value.Y, value.Z); }
        public override Quaternion GizmoOrientation => TerryTransform.EulerDegreesToQuaternion(new Vector3(RotationXDegrees, RotationYDegrees, RotationZDegrees));
        public override void ApplyTranslateDelta(Vector3 worldDelta) => SetPosition(PositionX + worldDelta.X, PositionY + worldDelta.Y, PositionZ + worldDelta.Z);
        public override void ApplyRotateDelta(Vector3 deltaEulerDegrees) => SetRotation(RotationXDegrees + deltaEulerDegrees.X, RotationYDegrees + deltaEulerDegrees.Y, RotationZDegrees + deltaEulerDegrees.Z);
        public override void ApplyScaleFactor(float factor) => SetScale(ScaleX * factor, ScaleY * factor, ScaleZ * factor);
    }

    public class BattlefieldBuildingFarViewModel(BattlefieldBuilding buildingFar) : BmdElementViewModel("Battlefield Building Far", buildingFar.BuildingKey, $"Version: {buildingFar.Version}")
    {
        public BattlefieldBuilding BuildingFar { get; } = buildingFar;
    }

    public class CaptureLocationViewModel(CaptureLocation captureLocation) : BmdElementViewModel("Capture Location", captureLocation.DatabaseKey, $"Type: {captureLocation.CapturePointType}")
    {
        public CaptureLocation CaptureLocation { get; } = captureLocation;
    }

    public class EFLineViewModel(EFLine efLine) : BmdElementViewModel("EF Line", efLine.Label, $"Purpose: {efLine.Purpose}")
    {
        public EFLine EFLine { get; } = efLine;
    }

    public class GoOutlineViewModel(GoOutline goOutline) : BmdElementViewModel("Go Outline", "", $"Vertices: {goOutline.VertexList?.Count ?? 0}")
    {
        public GoOutline GoOutline { get; } = goOutline;
    }

    public class NonTerrainOutlineViewModel(NonTerrainOutline nonTerrainOutline) : BmdElementViewModel("Non-Terrain Outline", "", $"Vertices: {nonTerrainOutline.VertexList?.Count ?? 0}")
    {
        public NonTerrainOutline NonTerrainOutline { get; } = nonTerrainOutline;
    }

    public class BuildingProjectileEmitterViewModel(BuildingProjectileEmitter buildingProjectileEmitter) : BmdElementViewModel("Building Projectile Emitter", buildingProjectileEmitter.SpecializedBuildingProjectileEmitterKey, $"Version: {buildingProjectileEmitter.BuildingProjectileEmitterVersion}")
    {
        public BuildingProjectileEmitter BuildingProjectileEmitter { get; } = buildingProjectileEmitter;
    }

    public class ZonesTemplateViewModel(ZonesTemplate zonesTemplate) : BmdElementViewModel("Zones Template", "", "")
    {
        public ZonesTemplate ZonesTemplate { get; } = zonesTemplate;
    }

    public class PlayableAreaViewModel(PlayableArea playableArea) : BmdElementViewModel("Playable Area", "", $"Version: {playableArea.PlayableAreaVersion}")
    {
        public PlayableArea PlayableArea { get; } = playableArea;
    }

    public class BmdInfoViewModel(BmdInfo bmd) : BmdElementViewModel("BMD", bmd.BmdString, $"Version: {bmd.Version}, Region: {bmd.RegionString}")
    {
        public BmdInfo Bmd { get; } = bmd;

        /// <summary>The referenced file, parsed; null when it is missing or failed to parse. Its
        /// elements are the <see cref="ChildElements"/>, and the 3D view draws them at <see cref="BmdInfo.Transform"/>.</summary>
        public BmdFile? ReferencedBmd { get; set; }
        public ObservableCollection<BmdElementViewModel> ChildElements { get; } = [];
        public bool IsExpanded { get; set; } = false;
        public bool HasChildren { get; set; } = false;

        public override ObservableCollection<BmdElementViewModel> Children => ChildElements;
    }

    public class DeploymentZoneViewModel : BmdElementViewModel
    {
        public DeploymentZone DeploymentZone { get; }

        public DeploymentZoneViewModel(DeploymentZone deploymentZone, int index) 
            : base("Deployment Zone", $"Zone {index + 1}", $"Version: {deploymentZone.Version}, Regions: {deploymentZone.DeploymentZoneRegions.Count}")
        {
            DeploymentZone = deploymentZone;
            
            foreach (var region in deploymentZone.DeploymentZoneRegions)
            {
                Children.Add(new DeploymentZoneRegionViewModel(region));
            }
        }
    }

    public class DeploymentZoneRegionViewModel : BmdElementViewModel
    {
        public DeploymentZoneRegion DeploymentZoneRegion { get; }

        public DeploymentZoneRegionViewModel(DeploymentZoneRegion deploymentZoneRegion) 
            : base("Deployment Zone Region", $"Region {deploymentZoneRegion.Id}", $"Version: {deploymentZoneRegion.Version}, Boundaries: {deploymentZoneRegion.Boundaries.Count}")
        {
            DeploymentZoneRegion = deploymentZoneRegion;
            
            foreach (var boundary in deploymentZoneRegion.Boundaries)
            {
                Children.Add(new BoundaryViewModel(boundary));
            }
        }
    }

    public class BoundaryViewModel(Boundary boundary) : BmdElementViewModel("Boundary", boundary.BoundaryType, $"Version: {boundary.Version}, Points: {boundary.PointList.Count}")
    {
        public Boundary Boundary { get; } = boundary;
    }

    public class DeploymentViewModel : BmdElementViewModel
    {
        public Deployment Deployment { get; }

        public DeploymentViewModel(Deployment deployment) 
            : base("Deployment", deployment.Category, $"Version: {deployment.Version}, Zones: {deployment.DeploymentZones.Count}")
        {
            Deployment = deployment;
            
            for (var i = 0; i < deployment.DeploymentZones.Count; i++)
            {
                Children.Add(new DeploymentZoneViewModel(deployment.DeploymentZones[i], i));
            }
        }
    }
}
