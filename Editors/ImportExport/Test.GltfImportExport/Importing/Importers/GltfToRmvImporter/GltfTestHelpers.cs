using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv.Helper;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.GameFormats.Animation;
using Shared.GameFormats.RigidModel.Transforms;
using Shared.TestUtility;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;

namespace Test.GltfImportExport.Importing.Importers.GltfImporterTest;

// Builders the glTF import tests share
internal static class GltfTestHelpers
{
    // A vertex at (x, y) facing +Z, fully weighted to joint 0
    public static VertexBuilder<VertexPositionNormalTangent, VertexTexture1, VertexJoints4> CreateVertex(float x, float y)
    {
        var vertex = new VertexBuilder<VertexPositionNormalTangent, VertexTexture1, VertexJoints4>();
        vertex.Geometry.Position = new Vector3(x, y, 0);
        vertex.Geometry.Normal = Vector3.UnitZ;
        vertex.Geometry.Tangent = new Vector4(1, 0, 0, 1);
        vertex.Material.TexCoord = new Vector2(x, y);
        vertex.Skinning.SetBindings((0, 1), (0, 0), (0, 0), (0, 0));
        return vertex;
    }

    // A 4x4 PNG of one colour
    public static string CreatePng(string directory, string fileName, Color color, PixelFormat pixelFormat = PixelFormat.Format32bppArgb)
    {
        var path = Path.Combine(directory, fileName);
        using var bitmap = new Bitmap(4, 4, pixelFormat);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }

    // An importer whose pack service lists the given containers and writes to destination through a real service
    public static GltfImporter CreateImporterWritingThrough(IPackFileContainer destination, IPackFileService writer,
        Func<List<IPackFileContainer>> containers, Action? beforeWrite = null)
    {
        var packFileService = new Mock<IPackFileService>();
        packFileService
            .Setup(service => service.GetActiveGamePackFileContainers())
            .Returns(containers);
        packFileService
            .Setup(service => service.AddFilesToPack(destination, It.IsAny<List<NewPackFileEntry>>()))
            .Callback<IPackFileContainer, List<NewPackFileEntry>>((container, entries) =>
            {
                beforeWrite?.Invoke();
                writer.AddFilesToPack(container, entries);
            });
        return new GltfImporter(packFileService.Object, Mock.Of<ISkeletonAnimationLookUpHelper>(), new RmvMaterialBuilder());
    }

    // An importer over the Karl test pack that writes into the settings' destination
    public static GltfImporter CreateImporter() => new(
        PackFileServiceTestHelper.CreateFromFolder(TestData.InputPack),
        Mock.Of<ISkeletonAnimationLookUpHelper>(),
        new RmvMaterialBuilder());

    // A destination already holding models\existing.bin, for checking a failed import leaves it alone
    public static PackFileContainer CreateDestinationWithExistingFile(
        out PackFile existingFile)
    {
        var destination = PackFileServiceTestHelper.CreatePackFile("test");
        existingFile = new PackFile("existing.bin", new MemorySource([7, 8, 9]));
        destination.FileList[@"models\existing.bin"] = existingFile;
        return destination;
    }

    public static void AssertDestinationUnchanged(
        PackFileContainer destination,
        PackFile existingFile)
    {
        Assert.That(destination.FileList, Has.Count.EqualTo(1));
        Assert.That(destination.FileList[@"models\existing.bin"], Is.SameAs(existingFile));
        Assert.That(existingFile.DataSource.ReadData(), Is.EqualTo(new byte[] { 7, 8, 9 }));
    }

    // A four-bone humanoid01 skeleton (root, two toes, head) whose head is height above the root
    public static AnimationFile CreateHumanoidSkeleton(float height = 2)
    {
        var frame = new AnimationFile.Frame
        {
            Transforms =
            [
                new RmvVector3(0, 0, 0),
                new RmvVector3(-0.25f, 0, 0),
                new RmvVector3(0.25f, 0, 0),
                new RmvVector3(0, height, 0),
            ],
            Quaternion = Enumerable.Repeat(
                new RmvVector4(0, 0, 0, 1),
                4).ToList(),
        };
        var part = new AnimationFile.AnimationPart
        {
            DynamicFrames = [frame, CloneFrame(frame)],
        };
        for (var boneIndex = 0; boneIndex < 4; boneIndex++)
        {
            part.TranslationMappings.Add(new AnimationFile.AnimationBoneMapping(boneIndex));
            part.RotationMappings.Add(new AnimationFile.AnimationBoneMapping(boneIndex));
        }

        return new AnimationFile
        {
            Header = new AnimationFile.AnimationHeader
            {
                Version = 7,
                SkeletonName = "humanoid01",
                AnimationTotalPlayTimeInSec = 0.1f,
            },
            Bones =
            [
                new AnimationFile.BoneInfo { Id = 0, ParentId = -1, Name = "root" },
                new AnimationFile.BoneInfo { Id = 1, ParentId = 0, Name = "toe_left_0" },
                new AnimationFile.BoneInfo { Id = 2, ParentId = 0, Name = "toe_right_0" },
                new AnimationFile.BoneInfo { Id = 3, ParentId = 0, Name = "head" },
            ],
            AnimationParts = [part],
        };
    }

    public static AnimationFile.Frame CloneFrame(AnimationFile.Frame frame) => new()
    {
        Transforms = frame.Transforms.ToList(),
        Quaternion = frame.Quaternion.ToList(),
    };
}
