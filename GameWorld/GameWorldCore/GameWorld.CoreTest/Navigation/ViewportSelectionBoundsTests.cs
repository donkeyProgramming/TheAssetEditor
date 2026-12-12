using GameWorld.Core.Animation;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Shaders;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Test.TestUtility;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;
using Shared.GameFormats.Animation;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Test.TestingUtility.TestUtility;

namespace GameWorld.Core.Test.Navigation
{
    public class ViewportSelectionBoundsTests
    {
        [Test]
        public void ObjectVertexFaceAndBoneBoundsUseRenderedWorldPose()
        {
            var geometry = MeshTestHelper.CreateTriangleMesh();
            geometry.ChangeVertexType(UiVertexFormat.Weighted, updateMesh: false);
            for (var i = 0; i < geometry.VertexArray.Length; i++)
                geometry.VertexArray[i].BlendWeights = new Vector4(0.25f, 0.75f, 0, 0);
            for (var i = 0; i < geometry.VertexArray.Length; i++)
                geometry.VertexArray[i].BlendIndices = new Vector4(0, 1, 0, 0);

            var frame = new AnimationFrame
            {
                BoneTransforms =
                [
                    new() { WorldTransform = Matrix.CreateTranslation(4, 0, 0) },
                    new() { WorldTransform = Matrix.CreateTranslation(0, 4, 0) }
                ]
            };
            var player = new AnimationPlayer { IsEnabled = true };
            player.SetManualFrame(frame);
            var mesh = new Rmv2MeshNode(geometry, new WeightedMaterial(), new SkinningMaterial(), player)
            {
                PivotPoint = new Vector3(0, 0, 2),
                Scale = new Vector3(2, 3, 4),
                Position = new Vector3(1, 2, 3),
                AttachmentOuterWorld = Matrix.CreateTranslation(5, 1, 0)
            };
            var root = new GroupNode();
            var group = root.AddObject(new GroupNode { ModelMatrix = Matrix.CreateRotationZ(MathHelper.PiOver2) });
            var parent = group.AddObject(new GroupNode { ModelMatrix = Matrix.CreateTranslation(10, 20, 30) });
            mesh.Parent = parent;

            var world = Matrix.CreateTranslation(0, 0, 2) * Matrix.CreateScale(2, 3, 4) *
                Matrix.CreateTranslation(1, 2, 3) * Matrix.CreateTranslation(5, 1, 0) *
                Matrix.CreateRotationZ(MathHelper.PiOver2) * Matrix.CreateTranslation(10, 20, 30);
            var skinnedPoints = new[] { new Vector3(1, 3, 0), new Vector3(2, 3, 0), new Vector3(1, 4, 0) }
                .Select(point => Vector3.Transform(point, world)).ToArray();
            var skeleton = GameSkeleton.CreateFromAnimationFile(new AnimationFile
            {
                Bones =
                [
                    new() { Id = 0, Name = "root", ParentId = -1 },
                    new() { Id = 1, Name = "tip", ParentId = 0 }
                ]
            }, player);
            var objects = new ObjectSelectionState();
            objects.ModifySelection([mesh], onlyRemove: false);
            var vertex = new VertexSelectionState(mesh, 0) { SelectedVertices = [1] };
            var edge = new EdgeSelectionState(mesh, [new MeshEdge(2, 1)]);
            var face = new FaceSelectionState { RenderObject = mesh, SelectedFaces = [0] };
            var bone = new BoneSelectionState(mesh) { Skeleton = skeleton, SelectedBones = [1] };
            var joint = Vector3.Transform(new Vector3(0, 4, 0), world);

            Assert.Multiple(() =>
            {
                Assert.That(SceneManager.GetRenderWorldMatrix(mesh), Is.EqualTo(world));
                CheckBounds(objects, BoundingBox.CreateFromPoints(skinnedPoints));
                CheckBounds(vertex, new BoundingBox(skinnedPoints[1], skinnedPoints[1]));
                CheckBounds(face, BoundingBox.CreateFromPoints(skinnedPoints));
                CheckBounds(edge, BoundingBox.CreateFromPoints(new Vector3[] { skinnedPoints[1], skinnedPoints[2] }));
                CheckBounds(bone, new BoundingBox(joint, joint));
            });

            var projection = Matrix.CreateOrthographic(10, 10, 0.01f, 100);
            var view = Matrix.CreateLookAt(joint + Vector3.Backward * 10, joint, Vector3.Up);
            Assert.That(IntersectionMath.IntersectBone(new Vector2(400, 300), mesh, skeleton, world,
                view * projection, 800, 600, out var boneIndex), Is.Not.Null);
            Assert.That(boneIndex, Is.EqualTo(1));
        }

        private static void CheckBounds(ISelectionState selection, BoundingBox expected)
        {
            Assert.That(ViewportSelectionBounds.TryGet(selection, out var bounds), Is.True);
            Assert.That(Vector3.Distance(bounds.Min, expected.Min), Is.LessThan(0.001));
            Assert.That(Vector3.Distance(bounds.Max, expected.Max), Is.LessThan(0.001));
        }

        private sealed class SkinningMaterial : CapabilityMaterial
        {
            internal SkinningMaterial() : base(CapabilityMaterialsEnum.SpecGlossPbr_Default, ShaderTypes.Pbr_SpecGloss, null)
            {
                Capabilities = [new AnimationCapability()];
            }

            protected override CapabilityMaterial CreateCloneInstance() => new SkinningMaterial();
        }
    }
}
