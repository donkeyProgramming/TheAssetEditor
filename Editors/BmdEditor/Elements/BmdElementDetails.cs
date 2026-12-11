using System;
using System.Text;
using Shared.GameFormats.Bmd;

namespace Editors.BmdEditor.Elements
{
    /// <summary>The text about the selected element in the editor's details panel.</summary>
    public static class BmdElementDetails
    {
        public static string Describe(BmdElementViewModel component)
        {
            var details = new StringBuilder();
            details.AppendLine($"Type: {component.ElementType}");
            details.AppendLine($"Name: {component.DisplayName}");
            details.AppendLine($"Description: {component.Description}");
            details.AppendLine();

            switch (component)
            {
                case PropInfoViewModel prop:
                    details.AppendLine("Prop Details:");
                    details.AppendLine($"  Version: {prop.Prop.PropInfoVersion}");
                    details.AppendLine($"  File Path: {prop.PropFilePath}");
                    details.AppendLine($"  Is Decal: {prop.Prop.IsDecal}");
                    details.AppendLine($"  Animated: {prop.Prop.Animated}");
                    details.AppendLine($"  Casts Shadow: {prop.Prop.CastsShadow}");
                    details.AppendLine($"  RMV2 Path: {prop.Prop.Rmv2Path}");
                    details.AppendLine($"  Transform: {prop.Prop.Transform}");
                    break;

                case VfxInfoViewModel vfx:
                    details.AppendLine("VFX Details:");
                    details.AppendLine($"  Version: {vfx.Vfx.VfxInfoVersion}");
                    details.AppendLine($"  VFX String: {vfx.Vfx.VfxString}");
                    details.AppendLine($"  Flag Version: {vfx.Vfx.Flags.FlagVersion}");
                    details.AppendLine($"  Allow In Outfield: {vfx.Vfx.Flags.AllowInOutfield}");
                    details.AppendLine($"  Clamp To Water: {vfx.Vfx.Flags.ClampToWaterSurface}");
                    details.AppendLine($"  Visible In Tactical: {vfx.Vfx.Flags.VisibleInTactical}");
                    details.AppendLine($"  Only Visible In Tactical: {vfx.Vfx.Flags.OnlyVisibleInTactical}");
                    details.AppendLine($"  Autoplay: {vfx.Vfx.Autoplay}");
                    details.AppendLine($"  Visible In Shroud: {vfx.Vfx.VisibleInShroud}");
                    details.AppendLine($"  Parent ID: {vfx.Vfx.ParentId}");
                    break;

                case PointLightInfoViewModel light:
                    details.AppendLine("Point Light Details:");
                    details.AppendLine($"  Version: {light.Light.PointLightInfoVersion}");
                    details.AppendLine($"  Position: ({light.Light.Position.X:F2}, {light.Light.Position.Y:F2}, {light.Light.Position.Z:F2})");
                    details.AppendLine($"  Radius: {light.Light.Radius:F2}");
                    details.AppendLine($"  Color: ({light.Light.Red:F2}, {light.Light.Green:F2}, {light.Light.Blue:F2})");
                    details.AppendLine($"  Color Scale: {light.Light.ColorScale:F2}");
                    details.AppendLine($"  Animation Type: {light.Light.AnimationTypeEnum}");
                    details.AppendLine($"  Animation Speed 1: {light.Light.AnimationSpeedScale1:F2}");
                    details.AppendLine($"  Animation Speed 2: {light.Light.AnimationSpeedScale2:F2}");
                    details.AppendLine($"  Color Min: {light.Light.ColorMin:F2}");
                    details.AppendLine($"  Random Offset: {light.Light.RandomOffset:F2}");
                    details.AppendLine($"  Falloff Type: {light.Light.FalloffType}");
                    details.AppendLine($"  Height Mode: {light.Light.HeightMode}");
                    details.AppendLine($"  Light Probe Only: {light.Light.LightProbeOnly}");
                    AppendFlags(details, light.Light.Flags);
                    break;

                case SpotLightInfoViewModel spotLight:
                    details.AppendLine("Spot Light Details:");
                    details.AppendLine($"  Version: {spotLight.Light.Version}");
                    details.AppendLine($"  Position: ({spotLight.Light.Position.X:F2}, {spotLight.Light.Position.Y:F2}, {spotLight.Light.Position.Z:F2})");
                    details.AppendLine($"  Length: {spotLight.Light.Length:F2}");
                    details.AppendLine($"  Inner Angle: {spotLight.Light.InnerAngleRadians:F2}");
                    details.AppendLine($"  Outer Angle: {spotLight.Light.OuterAngleRadians:F2}");
                    details.AppendLine($"  Color: ({spotLight.Light.IntensityRed:F2}, {spotLight.Light.IntensityGreen:F2}, {spotLight.Light.IntensityBlue:F2})");
                    details.AppendLine($"  PdlcMask: {spotLight.Light.PdlcMask}");
                    AppendFlags(details, spotLight.Light.Flags);
                    break;

                case SoundInfoViewModel sound:
                    details.AppendLine("Sound Details:");
                    details.AppendLine($"  Version: {sound.Sound.Version}");
                    details.AppendLine($"  Sound String: {sound.Sound.SoundString}");
                    details.AppendLine($"  Type: {sound.Sound.TypeString}");
                    details.AppendLine($"  Inner Radius: {sound.Sound.InnerRadius:F2}");
                    details.AppendLine($"  Outer Radius: {sound.Sound.OuterRadius:F2}");
                    details.AppendLine($"  Coord Count: {sound.Sound.CoordList.Length}");
                    details.AppendLine($"  Clamp To Surface: {sound.Sound.ClampToSurface}");
                    details.AppendLine($"  Height Mode: {sound.Sound.HeightMode}");
                    details.AppendLine($"  Campaign Type Mask: {sound.Sound.CampaignTypeMask}");
                    details.AppendLine($"  Direction Vector: ({sound.Sound.DirectionVector.X:F2}, {sound.Sound.DirectionVector.Y:F2}, {sound.Sound.DirectionVector.Z:F2})");
                    details.AppendLine($"  Up Vector: ({sound.Sound.UpVector.X:F2}, {sound.Sound.UpVector.Y:F2}, {sound.Sound.UpVector.Z:F2})");
                    details.AppendLine($"  Scope: {sound.Sound.Scope}");
                    break;

                case PolyMeshInfoViewModel mesh:
                    details.AppendLine("PolyMesh Details:");
                    details.AppendLine($"  Version: {mesh.Mesh.PolyMeshVersion}");
                    details.AppendLine($"  Material: {mesh.Mesh.MaterialString}");
                    details.AppendLine($"  Vertices: {mesh.Mesh.VertexList.Length}");
                    details.AppendLine($"  Triangles: {mesh.Mesh.TriangleList.Length / 3}");
                    AppendFlags(details, mesh.Mesh.Flags);
                    break;

                case LightProbeInfoViewModel probe:
                    details.AppendLine("Light Probe Details:");
                    details.AppendLine($"  Version: {probe.Probe.Version}");
                    details.AppendLine($"  Position: ({probe.Probe.Position.X:F2}, {probe.Probe.Position.Y:F2}, {probe.Probe.Position.Z:F2})");
                    details.AppendLine($"  Inner Radius: {probe.Probe.InnerRadius:F2}");
                    details.AppendLine($"  Outer Radius: {probe.Probe.OuterRadius:F2}");
                    details.AppendLine($"  Primary: {probe.Probe.Primary}");
                    details.AppendLine($"  Height Mode: {probe.Probe.HeightMode}");
                    break;

                case TerrainHoleInfoViewModel hole:
                    details.AppendLine("Terrain Hole Details:");
                    details.AppendLine($"  Version: {hole.Hole.TerrainHoleVersion}");
                    details.AppendLine($"  Position: ({hole.Hole.FirstVert.X:F2}, {hole.Hole.FirstVert.Y:F2}, {hole.Hole.FirstVert.Z:F2})");
                    AppendFlags(details, hole.Hole.Flags);
                    break;

                case CscInfoViewModel csc:
                    details.AppendLine("CSC Details:");
                    details.AppendLine($"  Version: {csc.Csc.Version}");
                    details.AppendLine($"  Scene File: {csc.Csc.SceneFile}");
                    details.AppendLine($"  Visible In Shroud: {csc.Csc.VisibleInShroud}");
                    break;

                case BmdInfoViewModel bmd:
                    details.AppendLine("BMD Details:");
                    details.AppendLine($"  Version: {bmd.Bmd.Version}");
                    details.AppendLine($"  BMD String: {bmd.Bmd.BmdString}");
                    details.AppendLine($"  Region: {bmd.Bmd.RegionString}");
                    details.AppendLine($"  Height Mode: {bmd.Bmd.HeightMode}");
                    break;

                case BattlefieldBuildingViewModel building:
                    details.AppendLine("Battlefield Building Details:");
                    details.AppendLine($"  Version: {building.Building.Version}");
                    details.AppendLine($"  Building Key: {building.Building.BuildingKey}");
                    details.AppendLine($"  Building Id: {building.Building.BuildingId}");
                    details.AppendLine($"  Position Type: {building.Building.PositionType}");
                    details.AppendLine($"  Height Mode: {building.Building.HeightMode}");
                    details.AppendLine($"  Parent Id: {building.Building.ParentId}");
                    details.AppendLine($"  Uid: {building.Building.Uid}");
                    break;

                case BattlefieldBuildingFarViewModel buildingFar:
                    details.AppendLine("Battlefield Building Far Details:");
                    details.AppendLine($"  Version: {buildingFar.BuildingFar.Version}");
                    details.AppendLine($"  Key: {buildingFar.BuildingFar.BuildingKey}");
                    break;

                case CaptureLocationViewModel captureLocation:
                    var location = captureLocation.CaptureLocation;
                    details.AppendLine("Capture Location Details:");
                    details.AppendLine($"  Key: {location.DatabaseKey}");
                    details.AppendLine($"  Type: {location.CapturePointType}");
                    details.AppendLine($"  Location: ({location.Location.X:F2}, {location.Location.Y:F2})");
                    details.AppendLine($"  Radius: {location.Radius:F2}");
                    details.AppendLine($"  Building Links: {location.BuildingLinks.Count}");
                    break;

                case EFLineViewModel efLine:
                    details.AppendLine("EF Line Details:");
                    details.AppendLine($"  Label: {efLine.EFLine.Label}");
                    details.AppendLine($"  Purpose: {efLine.EFLine.Purpose}");
                    break;

                case GoOutlineViewModel goOutline:
                    details.AppendLine("GO Outline Details:");
                    details.AppendLine($"  Vertices: {goOutline.GoOutline.VertexList.Count}");
                    break;

                case NonTerrainOutlineViewModel nonTerrainOutline:
                    details.AppendLine("Non-Terrain Outline Details:");
                    details.AppendLine($"  Vertices: {nonTerrainOutline.NonTerrainOutline.VertexList.Count}");
                    break;

                case BuildingProjectileEmitterViewModel emitter:
                    details.AppendLine("Building Projectile Emitter Details:");
                    details.AppendLine($"  Version: {emitter.BuildingProjectileEmitter.BuildingProjectileEmitterVersion}");
                    details.AppendLine($"  Location: ({emitter.BuildingProjectileEmitter.Location.X:F2}, {emitter.BuildingProjectileEmitter.Location.Y:F2}, {emitter.BuildingProjectileEmitter.Location.Z:F2})");
                    details.AppendLine($"  Key: {emitter.BuildingProjectileEmitter.SpecializedBuildingProjectileEmitterKey}");
                    break;

                case ZonesTemplateViewModel zonesTemplate:
                    details.AppendLine("Zones Template Details:");
                    details.AppendLine($"  Outline Points: {zonesTemplate.ZonesTemplate.Outline.Count}");
                    details.AppendLine($"  Lines: {zonesTemplate.ZonesTemplate.Lines.Count}");
                    break;

                case PlayableAreaViewModel playableArea:
                    details.AppendLine("Playable Area Details:");
                    details.AppendLine($"  Version: {playableArea.PlayableArea.PlayableAreaVersion}");
                    details.AppendLine($"  Has Been Set: {playableArea.PlayableArea.HasBeenSet}");
                    details.AppendLine($"  Bounding Box: ({playableArea.PlayableArea.BoundingBox[0]:F2}, {playableArea.PlayableArea.BoundingBox[1]:F2}, {playableArea.PlayableArea.BoundingBox[2]:F2}, {playableArea.PlayableArea.BoundingBox[3]:F2})");
                    details.AppendLine($"  Flag Version: {playableArea.PlayableArea.FlagVersion}");
                    details.AppendLine($"  Valid North: {playableArea.PlayableArea.ValidNorth}");
                    details.AppendLine($"  Valid South: {playableArea.PlayableArea.ValidSouth}");
                    details.AppendLine($"  Valid East: {playableArea.PlayableArea.ValidEast}");
                    details.AppendLine($"  Valid West: {playableArea.PlayableArea.ValidWest}");
                    break;

                case DeploymentViewModel deployment:
                    details.AppendLine("Deployment Details:");
                    details.AppendLine($"  Version: {deployment.Deployment.Version}");
                    details.AppendLine($"  Category: {deployment.Deployment.Category}");
                    details.AppendLine($"  Deployment Zones: {deployment.Deployment.DeploymentZones.Count}");
                    break;

                case DeploymentZoneViewModel deploymentZone:
                    details.AppendLine("Deployment Zone Details:");
                    details.AppendLine($"  Version: {deploymentZone.DeploymentZone.Version}");
                    details.AppendLine($"  Deployment Zone Regions: {deploymentZone.DeploymentZone.DeploymentZoneRegions.Count}");
                    break;

                case DeploymentZoneRegionViewModel deploymentZoneRegion:
                    details.AppendLine("Deployment Zone Region Details:");
                    details.AppendLine($"  Version: {deploymentZoneRegion.DeploymentZoneRegion.Version}");
                    details.AppendLine($"  Orientation: {deploymentZoneRegion.DeploymentZoneRegion.Orientation}");
                    details.AppendLine($"  Snap Facing: {deploymentZoneRegion.DeploymentZoneRegion.SnapFacing}");
                    details.AppendLine($"  Id: {deploymentZoneRegion.DeploymentZoneRegion.Id}");
                    details.AppendLine($"  Boundaries: {deploymentZoneRegion.DeploymentZoneRegion.Boundaries.Count}");
                    break;

                case BoundaryViewModel boundary:
                    details.AppendLine("Boundary Details:");
                    details.AppendLine($"  Version: {boundary.Boundary.Version}");
                    details.AppendLine($"  Boundary Type: {boundary.Boundary.BoundaryType}");
                    details.AppendLine($"  Points: {boundary.Boundary.PointList.Count}");
                    if (boundary.Boundary.PointList.Count > 0)
                    {
                        details.AppendLine("  First few points:");
                        for (var i = 0; i < Math.Min(3, boundary.Boundary.PointList.Count); i++)
                        {
                            var point = boundary.Boundary.PointList[i];
                            details.AppendLine($"    Point {i + 1}: ({point.X:F2}, {point.Y:F2})");
                        }
                        if (boundary.Boundary.PointList.Count > 3)
                        {
                            details.AppendLine($"    ... and {boundary.Boundary.PointList.Count - 3} more points");
                        }
                    }
                    break;

                default:
                    details.AppendLine("No additional details available for this component type.");
                    break;
            }

            return details.ToString();
        }

        private static void AppendFlags(StringBuilder details, BmdComponentFlags flags)
        {
            details.AppendLine($"  Flags Version: {flags.FlagVersion}");
            details.AppendLine($"  Allow In Outfield: {flags.AllowInOutfield}");
            details.AppendLine($"  Clamp To Surface: {flags.ClampToSurface}");
            details.AppendLine($"  Clamp To Water Surface: {flags.ClampToWaterSurface}");
            details.AppendLine($"  Season Spring: {flags.SeasonSpring}");
            details.AppendLine($"  Season Summer: {flags.SeasonSummer}");
            details.AppendLine($"  Season Autumn: {flags.SeasonAutumn}");
            details.AppendLine($"  Season Winter: {flags.SeasonWinter}");
            details.AppendLine($"  Visible In Tactical: {flags.VisibleInTactical}");
            details.AppendLine($"  Only Visible In Tactical: {flags.OnlyVisibleInTactical}");
        }
    }
}
